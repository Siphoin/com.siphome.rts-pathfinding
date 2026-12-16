#!/usr/bin/env python3
import argparse
import json
import os
import re
import stat
import sys
import xml.etree.ElementTree as ET
from collections import defaultdict
from pathlib import Path

MODIFIER_WORDS = {
    "public", "private", "protected", "internal",
    "static", "virtual", "override", "abstract", "sealed",
    "readonly", "extern", "unsafe", "new", "async",
    "partial", "const", "volatile", "ref"
}


def clean_inline_ws(text: str) -> str:
    text = re.sub(r"[ \t]+", " ", text)
    text = re.sub(r" *\r?\n *", "\n", text)
    text = re.sub(r"\n{3,}", "\n\n", text)
    return text.strip()


def xml_node_to_md(node: ET.Element | None) -> str:
    if node is None:
        return ""
    parts: list[str] = []
    if node.text:
        parts.append(node.text)

    for child in node:
        tag = child.tag
        if tag in ("see", "seealso"):
            ref = child.attrib.get("cref") or child.attrib.get("langword") or child.attrib.get("href") or ""
            ref = re.sub(r"^[A-Z]:", "", ref)
            parts.append(f"`{ref}`")
        elif tag in ("paramref", "typeparamref"):
            name = child.attrib.get("name", "")
            parts.append(f"`{name}`")
        elif tag == "c":
            parts.append(f"`{child.text or ''}`")
        elif tag == "code":
            code_text = (child.text or "").strip("\r\n")
            parts.append(f"\n```csharp\n{code_text}\n```\n")
        elif tag == "para":
            inner = xml_node_to_md(child)
            parts.append(f"\n\n{inner}\n\n")
        else:
            parts.append(xml_node_to_md(child))

        if child.tail:
            parts.append(child.tail)

    return clean_inline_ws("".join(parts))


def fallback_clean_xml_fragment(fragment: str) -> str:
    fragment = re.sub(
        r'<(?:see|seealso)\s+(?:cref|langword|href)="([^"]+)"\s*/?>',
        lambda m: f"`{re.sub(r'^[A-Z]:', '', m.group(1))}`",
        fragment,
    )
    fragment = re.sub(
        r'<(?:paramref|typeparamref)\s+name="([^"]+)"\s*/?>',
        r"`\1`",
        fragment,
    )
    fragment = re.sub(r"<c>(.*?)</c>", r"`\1`", fragment, flags=re.DOTALL)
    fragment = re.sub(r"</?para\s*/?>", "\n\n", fragment)
    fragment = re.sub(r"<[^>]+>", "", fragment)
    return clean_inline_ws(fragment)


def parse_xml_doc(xml_lines: list[str]) -> dict:
    result = {
        "summary": "",
        "remarks": "",
        "returns": "",
        "value": "",
        "example": "",
        "inheritdoc": False,
        "params": [],
        "typeparams": [],
        "exceptions": [],
    }
    if not xml_lines:
        return result

    raw_xml = "<doc>" + "\n".join(xml_lines) + "</doc>"
    try:
        root = ET.fromstring(raw_xml)
        if root.find("inheritdoc") is not None:
            result["inheritdoc"] = True

        for key in ("summary", "remarks", "returns", "value", "example"):
            node = root.find(key)
            if node is not None:
                result[key] = xml_node_to_md(node)

        for p_node in root.findall("param"):
            result["params"].append({
                "name": p_node.attrib.get("name", ""),
                "desc": xml_node_to_md(p_node),
            })

        for tp_node in root.findall("typeparam"):
            result["typeparams"].append({
                "name": tp_node.attrib.get("name", ""),
                "desc": xml_node_to_md(tp_node),
            })

        for ex_node in root.findall("exception"):
            cref = re.sub(r"^[A-Z]:", "", ex_node.attrib.get("cref", ""))
            result["exceptions"].append({
                "type": cref,
                "desc": xml_node_to_md(ex_node),
            })
    except ET.ParseError:
        joined = "\n".join(xml_lines)
        if "<inheritdoc" in joined:
            result["inheritdoc"] = True

        for key in ("summary", "remarks", "returns", "value", "example"):
            m = re.search(rf"<{key}>(.*?)</{key}>", joined, re.DOTALL)
            if m:
                result[key] = fallback_clean_xml_fragment(m.group(1))

        for m in re.finditer(r'<param\s+name="([^"]+)">(.*?)</param>', joined, re.DOTALL):
            result["params"].append({
                "name": m.group(1),
                "desc": fallback_clean_xml_fragment(m.group(2)),
            })

        for m in re.finditer(r'<typeparam\s+name="([^"]+)">(.*?)</typeparam>', joined, re.DOTALL):
            result["typeparams"].append({
                "name": m.group(1),
                "desc": fallback_clean_xml_fragment(m.group(2)),
            })

        for m in re.finditer(r'<exception\s+cref="([^"]+)">(.*?)</exception>', joined, re.DOTALL):
            cref = re.sub(r"^[A-Z]:", "", m.group(1))
            result["exceptions"].append({
                "type": cref,
                "desc": fallback_clean_xml_fragment(m.group(2)),
            })

    return result


def split_top_level_tokens(text: str) -> list[str]:
    tokens: list[str] = []
    current: list[str] = []
    depth = 0

    for ch in text:
        if ch in "<([":
            depth += 1
            current.append(ch)
        elif ch in ">)]":
            depth = max(0, depth - 1)
            current.append(ch)
        elif ch.isspace() and depth == 0:
            if current:
                tokens.append("".join(current))
                current.clear()
        else:
            current.append(ch)

    if current:
        tokens.append("".join(current))

    return tokens


def strip_modifiers_from_header(header: str) -> str:
    tokens = split_top_level_tokens(header)
    idx = 0
    while idx < len(tokens) and tokens[idx] in MODIFIER_WORDS:
        idx += 1
    return " ".join(tokens[idx:])


def find_top_level_char(text: str, target: str) -> int:
    depth = 0
    for idx, ch in enumerate(text):
        if ch == target and depth == 0:
            return idx
        if ch in "<([":
            depth += 1
        elif ch in ">)]":
            depth = max(0, depth - 1)
    return -1


def strip_top_level_initializer(decl: str) -> str:
    depth = 0
    in_str = False
    escape = False
    for idx, ch in enumerate(decl):
        if escape:
            escape = False
            continue
        if ch == "\\" and in_str:
            escape = True
            continue
        if ch == '"':
            in_str = not in_str
            continue
        if in_str:
            continue
        if ch in "<([":
            depth += 1
        elif ch in ">)]":
            depth = max(0, depth - 1)
        elif ch == "=" and depth == 0:
            prev_ch = decl[idx - 1] if idx > 0 else ""
            next_ch = decl[idx + 1] if idx + 1 < len(decl) else ""
            if next_ch in ("=", ">") or prev_ch in ("!", "<", ">", "="):
                continue
            return decl[:idx].strip()
    return decl.strip()


def extract_top_level_initializer(decl: str) -> str:
    depth = 0
    in_str = False
    escape = False
    for idx, ch in enumerate(decl):
        if escape:
            escape = False
            continue
        if ch == "\\" and in_str:
            escape = True
            continue
        if ch == '"':
            in_str = not in_str
            continue
        if in_str:
            continue
        if ch in "<([":
            depth += 1
        elif ch in ">)]":
            depth = max(0, depth - 1)
        elif ch == "=" and depth == 0:
            prev_ch = decl[idx - 1] if idx > 0 else ""
            next_ch = decl[idx + 1] if idx + 1 < len(decl) else ""
            if next_ch in ("=", ">") or prev_ch in ("!", "<", ">", "="):
                continue
            return decl[idx + 1 :].strip()
    return ""


def extract_return_type(header_only: str, kind: str) -> str:
    cleaned = strip_modifiers_from_header(header_only)
    if kind in ("Constructor", "Operator"):
        return ""

    if kind == "Delegate":
        cleaned = re.sub(r"^delegate\s+", "", cleaned).strip()

    if kind in ("Method", "Delegate"):
        open_idx = find_top_level_char(cleaned, "(")
        before_paren = cleaned[:open_idx].strip() if open_idx >= 0 else cleaned
        tokens = split_top_level_tokens(before_paren)
        if len(tokens) >= 2:
            return " ".join(tokens[:-1])
        return ""

    if kind == "Event":
        cleaned = re.sub(r"^event\s+", "", cleaned).strip()
        tokens = split_top_level_tokens(cleaned)
        if len(tokens) >= 2:
            return " ".join(tokens[:-1])
        return ""

    if kind == "Property":
        without_accessors = re.sub(r"\s*\{[^}]*\}\s*$", "", cleaned).strip()
        indexer_idx = find_top_level_char(without_accessors, "[")
        if indexer_idx >= 0:
            before_indexer = without_accessors[:indexer_idx].strip()
            tokens = split_top_level_tokens(before_indexer)
            if len(tokens) >= 2:
                return " ".join(tokens[:-1])
            return before_indexer
        tokens = split_top_level_tokens(without_accessors)
        if len(tokens) >= 2:
            return " ".join(tokens[:-1])
        return ""

    if kind == "Field":
        left_side = strip_top_level_initializer(cleaned)
        tokens = split_top_level_tokens(left_side)
        if len(tokens) >= 2:
            return " ".join(tokens[:-1])
        return ""

    return ""


def parse_signature_parameters(signature: str) -> list[dict[str, str]]:
    open_idx = find_top_level_char(signature, "(")
    if open_idx < 0:
        return []

    depth = 0
    close_idx = -1
    for idx in range(open_idx, len(signature)):
        ch = signature[idx]
        if ch in "<([":
            depth += 1
        elif ch in ">)]":
            depth -= 1
            if depth == 0 and ch == ")":
                close_idx = idx
                break

    if close_idx <= open_idx + 1:
        return []

    param_str = signature[open_idx + 1 : close_idx]
    parts: list[str] = []
    depth = 0
    current: list[str] = []
    in_str = False
    escape = False

    for ch in param_str:
        if escape:
            escape = False
            current.append(ch)
            continue
        if ch == "\\" and in_str:
            escape = True
            current.append(ch)
            continue
        if ch == '"':
            in_str = not in_str
            current.append(ch)
            continue
        if not in_str:
            if ch in "<([":
                depth += 1
            elif ch in ">)]":
                depth = max(0, depth - 1)

        if ch == "," and depth == 0 and not in_str:
            parts.append("".join(current).strip())
            current.clear()
        else:
            current.append(ch)

    if current:
        parts.append("".join(current).strip())

    parsed_params: list[dict[str, str]] = []
    for p in parts:
        if not p:
            continue
        eq_idx = find_top_level_char(p, "=")
        default_val = ""
        if eq_idx >= 0:
            default_val = p[eq_idx + 1 :].strip()
            decl_part = p[:eq_idx].strip()
        else:
            decl_part = p.strip()

        decl_part = re.sub(r"^(?:\[[^\]]+\]\s*)+", "", decl_part).strip()
        tokens = split_top_level_tokens(decl_part)
        if len(tokens) >= 2:
            p_name = tokens[-1]
            p_type = " ".join(tokens[:-1])
        else:
            p_name = decl_part
            p_type = "-"

        parsed_params.append({
            "name": p_name,
            "type": p_type,
            "default": default_val,
        })

    return parsed_params


def format_attributes(attributes: list[str]) -> list[str]:
    if not attributes:
        return []
    clean_attrs = [re.sub(r"\s+", " ", a).strip() for a in attributes if a.strip()]
    if not clean_attrs:
        return []
    return [f"- **Attributes:** {', '.join(f'`{a}`' for a in clean_attrs)}"]


def format_member_entry(sig: str, kind: str, doc_info: dict, attributes: list[str]) -> list[str]:
    out: list[str] = [f"#### `{sig}` _({kind})_", ""]

    if doc_info["summary"]:
        out.extend([doc_info["summary"], ""])
    elif doc_info["inheritdoc"]:
        out.extend(["_(Inherits interface/base documentation)_", ""])

    if doc_info["remarks"]:
        out.extend([f"> **Remarks:** {doc_info['remarks']}", ""])

    attr_lines = format_attributes(attributes)
    if attr_lines:
        out.extend(attr_lines)
        out.append("")

    if doc_info["typeparams"]:
        out.append("**Type Parameters:**")
        for tp in doc_info["typeparams"]:
            desc = f": {tp['desc']}" if tp["desc"] else ""
            out.append(f"- `{tp['name']}`{desc}")
        out.append("")

    if kind in ("Method", "Constructor", "Delegate", "Operator"):
        sig_params = parse_signature_parameters(sig)
        xml_param_map = {p["name"]: p["desc"] for p in doc_info["params"]}

        if sig_params or xml_param_map:
            out.append("| Parameter | Type | Default | Description |")
            out.append("| :--- | :--- | :--- | :--- |")
            seen_names: set[str] = set()

            for sp in sig_params:
                name = sp["name"]
                seen_names.add(name)
                p_type = f"`{sp['type']}`" if sp["type"] != "-" else "-"
                p_def = f"`{sp['default']}`" if sp["default"] else "-"
                p_desc = xml_param_map.get(name, "-").replace("|", "\\|").replace("\n", " ") or "-"
                out.append(f"| `{name}` | {p_type} | {p_def} | {p_desc} |")

            for xp in doc_info["params"]:
                if xp["name"] not in seen_names:
                    p_desc = xp["desc"].replace("|", "\\|").replace("\n", " ") or "-"
                    out.append(f"| `{xp['name']}` | - | - | {p_desc} |")

            out.append("")

    inferred_type = extract_return_type(sig, kind)

    if kind in ("Method", "Delegate"):
        if inferred_type and inferred_type != "void":
            if doc_info["returns"]:
                out.extend([f"- **Returns:** `{inferred_type}` — {doc_info['returns']}", ""])
            else:
                out.extend([f"- **Returns:** `{inferred_type}`", ""])
        elif doc_info["returns"]:
            out.extend([f"- **Returns:** {doc_info['returns']}", ""])
    elif kind in ("Property", "Field", "Event"):
        if inferred_type:
            value_desc = doc_info["value"] or doc_info["returns"]
            if value_desc:
                out.extend([f"- **Type:** `{inferred_type}` — {value_desc}", ""])
            else:
                out.extend([f"- **Type:** `{inferred_type}`", ""])
        elif doc_info["value"]:
            out.extend([f"- **Value:** {doc_info['value']}", ""])

    if doc_info["exceptions"]:
        out.append("- **Exceptions:**")
        for ex in doc_info["exceptions"]:
            out.append(f"  - `{ex['type']}`: {ex['desc']}")
        out.append("")

    if doc_info["example"]:
        out.extend(["**Example:**", doc_info["example"], ""])

    return out


def strip_line_comment(line: str) -> str:
    in_str = False
    escape = False
    for idx, ch in enumerate(line):
        if escape:
            escape = False
            continue
        if ch == "\\" and in_str:
            escape = True
            continue
        if ch == '"':
            in_str = not in_str
            continue
        if not in_str and ch == "/" and idx + 1 < len(line) and line[idx + 1] == "/":
            return line[:idx]
    return line


def make_anchor(title: str) -> str:
    anchor = title.lower()
    anchor = re.sub(r"[^\w\s-]", "", anchor)
    anchor = re.sub(r"\s+", "-", anchor).strip("-")
    return anchor


def parse_type_inheritance(clean_type_sig: str) -> tuple[str, list[str]]:
    colon_idx = find_top_level_char(clean_type_sig, ":")
    if colon_idx < 0:
        return clean_type_sig, []

    base_decl = clean_type_sig[:colon_idx].strip()
    rest = clean_type_sig[colon_idx + 1 :].strip()
    where_match = re.search(r"\bwhere\b", rest)
    if where_match:
        bases_str = rest[: where_match.start()].strip()
        where_clause = rest[where_match.start() :].strip()
        base_decl = f"{base_decl} {where_clause}"
    else:
        bases_str = rest

    bases: list[str] = []
    depth = 0
    current: list[str] = []
    for ch in bases_str:
        if ch in "<([":
            depth += 1
        elif ch in ">)]":
            depth = max(0, depth - 1)
        if ch == "," and depth == 0:
            bases.append("".join(current).strip())
            current.clear()
        else:
            current.append(ch)
    if current:
        bases.append("".join(current).strip())

    return base_decl, [b for b in bases if b]


def render_type_block(type_record: dict) -> list[str]:
    out: list[str] = []
    clean_sig = type_record["signature"]
    base_decl, inherits = parse_type_inheritance(clean_sig)

    out.extend([f"### `{base_decl}`", ""])

    if inherits:
        out.extend([f"- **Inherits / Implements:** {', '.join(f'`{b}`' for b in inherits)}", ""])

    attr_lines = format_attributes(type_record["attributes"])
    if attr_lines:
        out.extend(attr_lines)
        out.append("")

    doc_info = type_record["doc"]
    if doc_info["summary"]:
        out.extend([doc_info["summary"], ""])
    if doc_info["remarks"]:
        out.extend([f"> **Remarks:** {doc_info['remarks']}", ""])
    if doc_info["typeparams"]:
        out.append("**Type Parameters:**")
        for tp in doc_info["typeparams"]:
            desc = f": {tp['desc']}" if tp["desc"] else ""
            out.append(f"- `{tp['name']}`{desc}")
        out.append("")

    if type_record["is_enum"]:
        for item in type_record["enum_items"]:
            out.append(item)
        if type_record["enum_items"]:
            out.append("")
        return out

    category_order = [
        ("Field", "Fields & Constants"),
        ("Property", "Properties"),
        ("Constructor", "Constructors"),
        ("Method", "Methods"),
        ("Event", "Events"),
        ("Operator", "Operators"),
    ]

    grouped: dict[str, list[list[str]]] = defaultdict(list)
    for member in type_record["members"]:
        grouped[member["kind"]].append(member["lines"])

    for kind_key, section_title in category_order:
        if grouped[kind_key]:
            out.extend([f"**{section_title}**", ""])
            for m_lines in grouped[kind_key]:
                out.extend(m_lines)

    return out


def classify_member(full_sig: str, header_only: str, init_val: str, has_arrow: bool) -> tuple[str, str]:
    is_const_or_static_ro = (
        re.search(r"\bconst\b", header_only) is not None
        or (re.search(r"\bstatic\b", header_only) is not None and re.search(r"\breadonly\b", header_only) is not None)
    )

    if re.search(r"\bevent\b", header_only):
        return "Event", header_only

    paren_idx = find_top_level_char(header_only, "(")
    if paren_idx >= 0:
        before_paren = header_only[:paren_idx].strip()
        if re.search(r"\boperator\b", before_paren):
            return "Operator", header_only

        tokens_before_paren = [
            t for t in split_top_level_tokens(before_paren)
            if t not in MODIFIER_WORDS
        ]
        if len(tokens_before_paren) == 1:
            return "Constructor", header_only
        return "Method", header_only

    if re.search(r"\{[^}]*\b(get|set|init)\b", full_sig) or has_arrow:
        acc_match = re.search(r"(\{[^}]*\})", full_sig)
        if acc_match:
            accessors = re.sub(r"\s+", " ", acc_match.group(1)).strip()
            return "Property", f"{header_only} {accessors}"
        return "Property", f"{header_only} {{ get; }}"

    if is_const_or_static_ro and init_val:
        return "Field", f"{header_only} = {init_val}"

    return "Field", header_only


def process_file(cs_file: Path, repo_root: Path) -> list[dict]:
    lines = cs_file.read_text(encoding="utf-8-sig").splitlines()
    xml_buffer: list[str] = []
    attr_buffer: list[str] = []
    namespace = "Global"
    brace_depth = 0
    type_stack: list[dict] = []
    completed_types: list[dict] = []
    rel_path = cs_file.relative_to(repo_root).as_posix()

    i = 0
    while i < len(lines):
        raw_trimmed = lines[i].strip()
        if not raw_trimmed:
            i += 1
            continue

        if raw_trimmed.startswith("///"):
            xml_buffer.append(raw_trimmed[3:].strip())
            i += 1
            continue

        if raw_trimmed.startswith("//") or raw_trimmed.startswith("#"):
            i += 1
            continue

        trimmed = strip_line_comment(raw_trimmed).strip()
        if not trimmed:
            i += 1
            continue

        if trimmed.startswith("["):
            attr_lines = [trimmed]
            bracket_depth = trimmed.count("[") - trimmed.count("]")
            while bracket_depth > 0 and (i + 1) < len(lines):
                i += 1
                next_attr = strip_line_comment(lines[i].strip()).strip()
                attr_lines.append(next_attr)
                bracket_depth += next_attr.count("[") - next_attr.count("]")
            attr_buffer.append(" ".join(attr_lines))
            i += 1
            continue

        open_braces = trimmed.count("{")
        close_braces = trimmed.count("}")

        ns_match = re.match(r"^namespace\s+([\w\.]+)", trimmed)
        if ns_match:
            namespace = ns_match.group(1)
            brace_depth += open_braces - close_braces
            xml_buffer.clear()
            attr_buffer.clear()
            i += 1
            continue

        current_type = type_stack[-1] if type_stack else None

        if current_type and current_type["is_enum"] and brace_depth == current_type["member_depth"]:
            if trimmed.startswith("}"):
                finished = type_stack.pop()
                if finished["is_public"]:
                    completed_types.append(finished)
                brace_depth += open_braces - close_braces
                xml_buffer.clear()
                attr_buffer.clear()
                i += 1
                continue

            enum_item = trimmed.rstrip(",").strip()
            if enum_item:
                doc_info = parse_xml_doc(xml_buffer)
                if doc_info["summary"]:
                    current_type["enum_items"].append(f"- `{enum_item}` — {doc_info['summary']}")
                else:
                    current_type["enum_items"].append(f"- `{enum_item}`")
            xml_buffer.clear()
            attr_buffer.clear()
            brace_depth += open_braces - close_braces
            i += 1
            continue

        delegate_match = re.match(
            r"^(?:(?:public|internal|private|protected|new|unsafe)\s+)*\bdelegate\s+",
            trimmed,
        )
        if delegate_match:
            is_public_del = re.search(r"\bpublic\b", trimmed) is not None
            sig_lines = [trimmed]
            while ";" not in sig_lines[-1] and (i + 1) < len(lines):
                i += 1
                sig_lines.append(strip_line_comment(lines[i].strip()).strip())

            full_sig = re.sub(r"\s+", " ", " ".join(sig_lines)).rstrip(";").strip()
            full_sig = re.sub(r"\(\s+", "(", full_sig)
            full_sig = re.sub(r"\s+\)", ")", full_sig)

            if is_public_del:
                doc_info = parse_xml_doc(xml_buffer)
                if current_type and current_type["is_public"]:
                    current_type["members"].append({
                        "kind": "Method",
                        "lines": format_member_entry(full_sig, "Delegate", doc_info, attr_buffer),
                    })
                elif current_type is None:
                    completed_types.append({
                        "namespace": namespace,
                        "file": rel_path,
                        "is_public": True,
                        "is_enum": False,
                        "is_interface": False,
                        "is_delegate": True,
                        "signature": full_sig,
                        "doc": doc_info,
                        "attributes": list(attr_buffer),
                        "enum_items": [],
                        "members": [],
                        "member_depth": brace_depth,
                    })

            xml_buffer.clear()
            attr_buffer.clear()
            i += 1
            continue

        type_match = re.match(
            r"^(?:(?:public|internal|private|protected|static|sealed|abstract|readonly|partial|ref)\s+)*\b(class|struct|interface|enum|record)\s+",
            trimmed,
        )
        if type_match:
            is_public_type = re.search(r"\bpublic\b", trimmed) is not None
            type_kind = type_match.group(1)
            is_enum_type = type_kind == "enum"
            is_interface_type = type_kind == "interface"

            sig_lines = [trimmed]
            acc_open = open_braces
            acc_close = close_braces

            while acc_open == 0 and ";" not in sig_lines[-1] and (i + 1) < len(lines):
                i += 1
                next_trim = strip_line_comment(lines[i].strip()).strip()
                sig_lines.append(next_trim)
                acc_open += next_trim.count("{")
                acc_close += next_trim.count("}")

            raw_type_sig = " ".join(sig_lines)
            is_bodyless_record = acc_open == 0 and ";" in raw_type_sig
            clean_type_sig = re.sub(r"\s+", " ", re.sub(r"[\{;].*$", "", raw_type_sig)).strip()
            doc_info = parse_xml_doc(xml_buffer)

            type_record = {
                "namespace": namespace,
                "file": rel_path,
                "is_public": is_public_type,
                "is_enum": is_enum_type,
                "is_interface": is_interface_type,
                "is_delegate": False,
                "signature": clean_type_sig,
                "doc": doc_info,
                "attributes": list(attr_buffer),
                "enum_items": [],
                "members": [],
                "member_depth": brace_depth + (acc_open - acc_close),
            }

            if is_bodyless_record:
                if is_public_type:
                    completed_types.append(type_record)
            else:
                type_stack.append(type_record)
                brace_depth = type_record["member_depth"]

            xml_buffer.clear()
            attr_buffer.clear()
            i += 1
            continue

        is_member_level = current_type is not None and brace_depth == current_type["member_depth"]
        is_interface_member = (
            is_member_level
            and current_type["is_public"]
            and current_type["is_interface"]
            and not trimmed.startswith(("{", "}"))
            and not re.match(r"^(private|internal|protected)\b", trimmed)
        )
        is_public_member = (
            is_member_level
            and current_type["is_public"]
            and re.match(
                r"^(?:(?:public|static|virtual|override|abstract|sealed|readonly|extern|unsafe|new|async|partial|const|volatile)\s+)*\bpublic\b",
                trimmed,
            ) is not None
        )

        if is_public_member or is_interface_member:
            sig_lines = [trimmed]
            acc_open = open_braces
            acc_close = close_braces
            paren_balance = trimmed.count("(") - trimmed.count(")")

            while (paren_balance > 0 or not re.search(r"[\{;]|=>", sig_lines[-1])) and (i + 1) < len(lines):
                i += 1
                next_trim = strip_line_comment(lines[i].strip()).strip()
                sig_lines.append(next_trim)
                acc_open += next_trim.count("{")
                acc_close += next_trim.count("}")
                paren_balance += next_trim.count("(") - next_trim.count(")")

            full_sig = " ".join(sig_lines)
            doc_info = parse_xml_doc(xml_buffer)

            has_arrow = "=>" in full_sig
            before_body = re.sub(r"\s*\{.*$", "", full_sig)
            before_body = re.sub(r"\s*=>.*$", "", before_body)
            before_body = re.sub(r";.*$", "", before_body)
            before_body = re.sub(r"\s+", " ", before_body).strip()
            before_body = re.sub(r"\(\s+", "(", before_body)
            before_body = re.sub(r"\s+\)", ")", before_body)

            header_only = strip_top_level_initializer(before_body)
            init_val = extract_top_level_initializer(before_body)
            kind, display_sig = classify_member(full_sig, header_only, init_val, has_arrow)

            current_type["members"].append({
                "kind": kind,
                "lines": format_member_entry(display_sig, kind, doc_info, attr_buffer),
            })

            if acc_open > acc_close:
                balance = acc_open - acc_close
                while balance > 0 and (i + 1) < len(lines):
                    i += 1
                    body_line = strip_line_comment(lines[i])
                    balance += body_line.count("{") - body_line.count("}")

            xml_buffer.clear()
            attr_buffer.clear()
            i += 1
            continue

        brace_depth += open_braces - close_braces
        while type_stack and brace_depth < type_stack[-1]["member_depth"]:
            finished = type_stack.pop()
            if finished["is_public"]:
                completed_types.append(finished)

        xml_buffer.clear()
        attr_buffer.clear()
        i += 1

    while type_stack:
        finished = type_stack.pop()
        if finished["is_public"]:
            completed_types.append(finished)

    return completed_types


def detect_package_name(repo_root: Path) -> str:
    pkg_json = repo_root / "package.json"
    if pkg_json.is_file():
        try:
            data = json.loads(pkg_json.read_text(encoding="utf-8-sig"))
            if isinstance(data.get("name"), str) and data["name"].strip():
                return data["name"].strip()
        except Exception:
            pass
    return repo_root.name


def install_cli(command_name: str = "siphome-docgen") -> None:
    script_path = Path(__file__).resolve()

    if sys.platform.startswith("win"):
        import winreg

        install_dir = Path(os.environ.get("LOCALAPPDATA", Path.home() / "AppData" / "Local")) / "Siphome" / "DocGen"
        install_dir.mkdir(parents=True, exist_ok=True)
        cmd_path = install_dir / f"{command_name}.cmd"
        cmd_content = f'@echo off\r\n"{sys.executable}" "{script_path}" %*\r\n'
        cmd_path.write_text(cmd_content, encoding="utf-8")

        with winreg.OpenKey(winreg.HKEY_CURRENT_USER, r"Environment", 0, winreg.KEY_READ | winreg.KEY_WRITE) as key:
            try:
                current_path, reg_type = winreg.QueryValueEx(key, "Path")
            except FileNotFoundError:
                current_path, reg_type = "", winreg.REG_EXPAND_SZ

            entries = [p.strip() for p in current_path.split(";") if p.strip()]
            norm_install = os.path.normcase(str(install_dir))
            if not any(os.path.normcase(p) == norm_install for p in entries):
                entries.append(str(install_dir))
                winreg.SetValueEx(key, "Path", 0, reg_type, ";".join(entries))

            app_paths_subkey = rf"Software\Microsoft\Windows\CurrentVersion\App Paths\{command_name}.cmd"
            with winreg.CreateKey(winreg.HKEY_CURRENT_USER, app_paths_subkey) as app_key:
                winreg.SetValueEx(app_key, "", 0, winreg.REG_SZ, str(cmd_path))
                winreg.SetValueEx(app_key, "Path", 0, winreg.REG_SZ, str(install_dir))

        print(f"Installed '{command_name}' -> {cmd_path}")
        print(f"Registered in HKCU\\Environment\\Path and App Paths. Restart terminal to use '{command_name}'.")
    else:
        bin_dir = Path.home() / ".local" / "bin"
        bin_dir.mkdir(parents=True, exist_ok=True)
        link_path = bin_dir / command_name

        current_mode = script_path.stat().st_mode
        script_path.chmod(current_mode | stat.S_IXUSR | stat.S_IXGRP | stat.S_IXOTH)

        if link_path.exists() or link_path.is_symlink():
            link_path.unlink()
        link_path.symlink_to(script_path)

        path_env = os.environ.get("PATH", "")
        print(f"Linked '{command_name}' -> {script_path} (at {link_path})")
        if str(bin_dir) not in path_env.split(":"):
            shell_rc = "~/.zshrc" if sys.platform == "darwin" else "~/.bashrc"
            print(f"Note: add 'export PATH=\"$HOME/.local/bin:$PATH\"' to {shell_rc} if not already present.")


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--runtime-dir", default="Runtime")
    parser.add_argument("--output-file", default="docs/API_REFERENCE.md")
    parser.add_argument("--package-name", default=None)
    parser.add_argument("--install", action="store_true", help="Install/link CLI globally for Windows, macOS, or Linux")
    parser.add_argument("--command-name", default="siphome-docgen")
    args = parser.parse_args()

    if args.install:
        install_cli(args.command_name)
        return

    repo_root = Path.cwd()
    pkg_name = args.package_name or detect_package_name(repo_root)
    runtime_path = repo_root / args.runtime_dir
    output_path = repo_root / args.output_file
    output_path.parent.mkdir(parents=True, exist_ok=True)

    all_types: list[dict] = []
    for cs_file in sorted(runtime_path.rglob("*.cs")):
        all_types.extend(process_file(cs_file, repo_root))

    by_namespace: dict[str, list[dict]] = defaultdict(list)
    for t in all_types:
        by_namespace[t["namespace"]].append(t)

    header = [
        f"# API Reference — `{pkg_name}`",
        "",
        "_Auto-generated from C# signatures and XML documentation comments in `Runtime/`._",
        "",
    ]

    toc: list[str] = ["## Table of Contents", ""]
    body: list[str] = []

    for ns in sorted(by_namespace.keys()):
        ns_anchor = make_anchor(ns)
        toc.append(f"- [`{ns}`](#{ns_anchor})")
        body.extend([f"## {ns}", ""])

        for t in by_namespace[ns]:
            if t["is_delegate"]:
                short_name = t["signature"]
                type_anchor = make_anchor(f"{short_name} delegate")
                toc.append(f"  - [`{short_name}`](#{type_anchor})")
                body.extend([f"_Defined in `{t['file']}`_", ""])
                body.extend(format_member_entry(t["signature"], "Delegate", t["doc"], t["attributes"]))
                body.extend(["---", ""])
            else:
                base_decl, _ = parse_type_inheritance(t["signature"])
                type_anchor = make_anchor(base_decl)
                toc.append(f"  - [`{base_decl}`](#{type_anchor})")
                body.extend([f"_Defined in `{t['file']}`_", ""])
                body.extend(render_type_block(t))
                body.extend(["---", ""])

    toc.extend(["", "---", ""])
    final_text = "\n".join(header + toc + body)
    output_path.write_text(final_text, encoding="utf-8")
    print(f"Generated {args.output_file} for {pkg_name} ({len(final_text)} chars, {len(all_types)} public types).")


if __name__ == "__main__":
    main()
