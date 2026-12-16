#!/usr/bin/env python3
import argparse
import json
import os
import re
import shutil
import stat
import sys
import xml.etree.ElementTree as ET
from pathlib import Path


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


def parse_parameter_types(signature: str) -> dict[str, str]:
    param_map: dict[str, str] = {}
    open_idx = signature.find("(")
    if open_idx < 0:
        return param_map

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
        return param_map

    param_str = signature[open_idx + 1 : close_idx]
    parts: list[str] = []
    depth = 0
    current: list[str] = []

    for ch in param_str:
        if ch in "<([":
            depth += 1
        elif ch in ">)]":
            depth -= 1

        if ch == "," and depth == 0:
            parts.append("".join(current).strip())
            current.clear()
        else:
            current.append(ch)

    if current:
        parts.append("".join(current).strip())

    for p in parts:
        no_default = p.split("=")[0].strip()
        tokens = no_default.split()
        if len(tokens) >= 2:
            p_name = tokens[-1]
            p_type = " ".join(tokens[:-1])
            param_map[p_name] = p_type

    return param_map


def format_member_entry(sig: str, kind: str, doc_info: dict) -> list[str]:
    out: list[str] = [f"#### `{sig}` _({kind})_", ""]

    if doc_info["summary"]:
        out.extend([doc_info["summary"], ""])
    elif doc_info["inheritdoc"]:
        out.extend(["_(Inherits interface/base documentation)_", ""])

    if doc_info["remarks"]:
        out.extend([f"> **Remarks:** {doc_info['remarks']}", ""])

    if kind in ("Method", "Constructor") and doc_info["params"]:
        param_types = parse_parameter_types(sig)
        out.append("| Parameter | Type | Description |")
        out.append("| :--- | :--- | :--- |")
        for p in doc_info["params"]:
            p_type = f"`{param_types[p['name']]}`" if p["name"] in param_types else "-"
            p_desc = p["desc"].replace("|", "\\|").replace("\n", " ")
            out.append(f"| `{p['name']}` | {p_type} | {p_desc} |")
        out.append("")

    if doc_info["returns"]:
        out.extend([f"- **Returns:** {doc_info['returns']}", ""])

    if doc_info["value"]:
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


def process_file(cs_file: Path, repo_root: Path) -> str:
    lines = cs_file.read_text(encoding="utf-8-sig").splitlines()
    xml_buffer: list[str] = []
    namespace = ""
    entries: list[str] = []
    brace_depth = 0
    type_stack: list[dict] = []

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
            bracket_depth = trimmed.count("[") - trimmed.count("]")
            while bracket_depth > 0 and (i + 1) < len(lines):
                i += 1
                next_attr = strip_line_comment(lines[i].strip()).strip()
                bracket_depth += next_attr.count("[") - next_attr.count("]")
            i += 1
            continue

        open_braces = trimmed.count("{")
        close_braces = trimmed.count("}")

        ns_match = re.match(r"^namespace\s+([\w\.]+)", trimmed)
        if ns_match:
            namespace = ns_match.group(1)
            brace_depth += open_braces - close_braces
            xml_buffer.clear()
            i += 1
            continue

        current_type = type_stack[-1] if type_stack else None

        if current_type and current_type["is_enum"] and brace_depth == current_type["member_depth"]:
            if trimmed.startswith("}"):
                type_stack.pop()
                brace_depth += open_braces - close_braces
                xml_buffer.clear()
                i += 1
                continue

            enum_item = trimmed.rstrip(",").strip()
            if enum_item:
                doc_info = parse_xml_doc(xml_buffer)
                if doc_info["summary"]:
                    entries.append(f"- `{enum_item}` — {doc_info['summary']}")
                else:
                    entries.append(f"- `{enum_item}`")
            xml_buffer.clear()
            brace_depth += open_braces - close_braces
            i += 1
            continue

        type_match = re.match(
            r"^(?:(?:public|internal|private|protected|static|sealed|abstract|readonly|partial|ref)\s+)*\b(class|struct|interface|enum)\s+",
            trimmed,
        )
        if type_match:
            is_public_type = re.search(r"\bpublic\b", trimmed) is not None
            is_enum_type = type_match.group(1) == "enum"
            is_interface_type = type_match.group(1) == "interface"

            sig_lines = [trimmed]
            acc_open = open_braces
            acc_close = close_braces

            while acc_open == 0 and (i + 1) < len(lines):
                i += 1
                next_trim = strip_line_comment(lines[i].strip()).strip()
                sig_lines.append(next_trim)
                acc_open += next_trim.count("{")
                acc_close += next_trim.count("}")

            clean_type_sig = re.sub(r"\s+", " ", re.sub(r"\s*\{.*$", "", " ".join(sig_lines))).strip()
            member_depth = brace_depth + (acc_open - acc_close)

            if is_public_type:
                doc_info = parse_xml_doc(xml_buffer)
                entries.extend([f"### `{clean_type_sig}`", ""])
                if doc_info["summary"]:
                    entries.extend([doc_info["summary"], ""])
                if doc_info["remarks"]:
                    entries.extend([f"> **Remarks:** {doc_info['remarks']}", ""])
                if doc_info["typeparams"]:
                    entries.append("**Type Parameters:**")
                    for tp in doc_info["typeparams"]:
                        entries.append(f"- `{tp['name']}`: {tp['desc']}")
                    entries.append("")

            type_stack.append({
                "is_public": is_public_type,
                "is_enum": is_enum_type,
                "is_interface": is_interface_type,
                "member_depth": member_depth,
            })

            brace_depth = member_depth
            xml_buffer.clear()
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
            and re.match(r"^(?:(?:public|static|virtual|override|abstract|sealed|readonly|extern|unsafe|new|async|partial|const)\s+)*\bpublic\b", trimmed) is not None
        )

        if is_public_member or is_interface_member:
            sig_lines = [trimmed]
            acc_open = open_braces
            acc_close = close_braces

            while not re.search(r"[\{;]|=>", sig_lines[-1]) and (i + 1) < len(lines):
                i += 1
                next_trim = strip_line_comment(lines[i].strip()).strip()
                sig_lines.append(next_trim)
                acc_open += next_trim.count("{")
                acc_close += next_trim.count("}")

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

            if re.search(r"\bevent\b", header_only):
                kind = "Event"
                display_sig = header_only
            elif "(" in header_only:
                before_paren = header_only[: header_only.index("(")].strip()
                if re.search(r"\boperator\b", before_paren):
                    kind = "Operator"
                    display_sig = header_only
                else:
                    tokens_before_paren = [
                        t for t in before_paren.split()
                        if t not in ("public", "private", "protected", "internal", "static", "extern", "unsafe")
                    ]
                    if len(tokens_before_paren) == 1:
                        kind = "Constructor"
                    else:
                        kind = "Method"
                    display_sig = header_only
            elif re.search(r"\{[^}]*\b(get|set|init)\b", full_sig) or has_arrow:
                kind = "Property"
                acc_match = re.search(r"(\{[^}]*\})", full_sig)
                if acc_match:
                    accessors = re.sub(r"\s+", " ", acc_match.group(1)).strip()
                    display_sig = f"{header_only} {accessors}"
                else:
                    display_sig = f"{header_only} {{ get; }}"
            else:
                kind = "Field"
                display_sig = header_only

            entries.extend(format_member_entry(display_sig, kind, doc_info))

            if acc_open > acc_close:
                balance = acc_open - acc_close
                while balance > 0 and (i + 1) < len(lines):
                    i += 1
                    body_line = strip_line_comment(lines[i])
                    balance += body_line.count("{") - body_line.count("}")

            xml_buffer.clear()
            i += 1
            continue

        brace_depth += open_braces - close_braces
        while type_stack and brace_depth < type_stack[-1]["member_depth"]:
            type_stack.pop()
        xml_buffer.clear()
        i += 1

    if not entries:
        return ""

    rel_path = cs_file.relative_to(repo_root).as_posix()
    section = [f"## {namespace} — `{rel_path}`", ""]
    section.extend(entries)
    section.extend(["---", ""])
    return "\n".join(section)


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

    header = [
        f"# API Reference — `{pkg_name}`",
        "",
        "_Auto-generated from XML documentation comments in `Runtime/`._",
        "",
    ]

    sections: list[str] = []
    for cs_file in sorted(runtime_path.rglob("*.cs")):
        sec = process_file(cs_file, repo_root)
        if sec:
            sections.append(sec)

    final_text = "\n".join(header) + "\n".join(sections)
    output_path.write_text(final_text, encoding="utf-8")
    print(f"Generated {args.output_file} for {pkg_name} ({len(final_text)} chars).")


if __name__ == "__main__":
    main()
