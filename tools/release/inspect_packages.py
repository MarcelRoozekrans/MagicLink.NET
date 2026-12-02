"""Checks the content of the NuGet packages before they are pushed to nuget.org.

Usage: python3 tools/release/inspect_packages.py <nupkg directory> <expected version> [--source <repository root>]

A NuGet version can be unlisted but never replaced, so the pack job of ci.yml runs this on every push and pull request,
and the publish job of release-please.yml runs it again between the pack and the push. It reads each .nupkg as a zip
file and checks the nuspec metadata, the files in the package and the DLL itself. Every entry in a package must match
the allowlist below, so a new file in a package fails the check until the allowlist names it.

The migration scripts in the PostgreSql package are compared, by name and byte for byte, with the .sql files of the
repository that was packed, --source, which defaults to the repository this script lives in. .gitattributes checks
every text file out with LF and the pack copies the files unchanged, so no line endings are normalised. The publish job runs main's copy of this script
against the packages of a release tag, so it passes the tag's checkout as --source.

All problems are listed at once, and the exit code is 1 when there is any. Standard library only.
"""
from __future__ import annotations

import pathlib
import re
import struct
import sys
import xml.etree.ElementTree as ET
import zipfile

REPO_ROOT = pathlib.Path(__file__).resolve().parents[2]

AUTHORS = "Marcel Roozekrans"
LICENSE = "MIT"
PROJECT_URL = "https://marcelroozekrans.github.io/MagicLink.NET/"
REPOSITORY_URL = "https://github.com/MarcelRoozekrans/MagicLink.NET"
TARGET_FRAMEWORK = "net10.0"
ICON_LIMIT = 1024 * 1024
PNG_SIGNATURE = b"\x89PNG\r\n\x1a\n"

# Each package with the MagicLink packages it depends on, from the ProjectReferences in its csproj, and the shared
# frameworks it references.
PACKAGES: dict[str, dict[str, tuple[str, ...]]] = {
    "MagicLink.NET": {"depends_on": (), "frameworks": ("Microsoft.AspNetCore.App",)},
    "MagicLink.NET.PostgreSql": {"depends_on": (), "frameworks": ()},
}

# The package that ships its migration scripts for a DBA, and the source folders they are packed from, relative to the
# repository root, as in its csproj.
SQL_PACKAGE = "MagicLink.NET.PostgreSql"
SQL_SOURCES = {
    "sql/": "src/MagicLink.NET.PostgreSql/Migrations",
    "sql/scheduling/": "src/MagicLink.NET.PostgreSql/JobStoreMigrations",
}

# Entries every package holds; NuGet writes the first four itself.
COMMON_ENTRIES = (
    r"_rels/\.rels",
    r"\[Content_Types\]\.xml",
    r"package/services/metadata/core-properties/[0-9a-z]+\.psmdcp",
    r"{id}\.nuspec",
    r"README\.md",
    r"icon\.png",
    r"lib/net10\.0/{id}\.dll",
    r"lib/net10\.0/{id}\.xml",
)
SQL_ENTRIES = (r"sql/[0-9]{3}_[a-z0-9_]+\.sql", r"sql/scheduling/[0-9]{3}_[a-z0-9_]+\.sql")

# Named separately from the allowlist so that the report says why such a file must not ship.
STRAY_FILES = re.compile(
    r"(^|/)(tests?|obj|bin|\.git|\.vs|\.idea)/"
    r"|(^|/)(appsettings[^/]*\.json|secrets\.json|\.env[^/]*|[^/]*\.user)$"
    r"|\.(pfx|p12|key|pem|snk|pdb|snupkg)$",
    re.IGNORECASE,
)
SECRETS = re.compile(
    rb"-----BEGIN [A-Z ]*PRIVATE KEY-----"
    rb"|\bgh[pousr]_[A-Za-z0-9]{36}\b|\bgithub_pat_[A-Za-z0-9_]{40,}"
    rb"|\bAKIA[0-9A-Z]{16}\b|\boy2[a-z0-9]{43}\b|\bxox[abprs]-[A-Za-z0-9-]{10,}"
)
TEXT_SUFFIXES = (".md", ".xml", ".sql", ".nuspec", ".json", ".txt", ".rels", ".psmdcp")
# Analyzers and source generators are build-time only and must not reach a consumer as a dependency.
BUILD_ONLY_DEPENDENCY = re.compile(r"(\.Generator|Analyzers?)$")


def expected_sql_scripts(source: pathlib.Path = REPO_ROOT) -> dict[str, bytes]:
    """The package paths of the migration scripts in the repository at source, with their contents."""
    return {
        prefix + path.name: path.read_bytes()
        for prefix, folder in SQL_SOURCES.items()
        for path in sorted((source / folder).glob("*.sql"))
    }


def _local(tag: str) -> str:
    return tag.rsplit("}", 1)[-1]


def _child(element: ET.Element, name: str) -> ET.Element | None:
    return next((child for child in element if _local(child.tag) == name), None)


def _text(element: ET.Element, name: str) -> str:
    child = _child(element, name)
    return (child.text or "").strip() if child is not None else ""


def _informational_version_found(dll: bytes, version: str) -> bool:
    # AssemblyInformationalVersion is a length-prefixed UTF-8 string followed by 00 00: the version, then +<commit> from
    # Source Link. The byte before it must be its length, so a longer version that ends in this one does not match.
    pattern = re.escape(version.encode("utf-8")) + rb"(?:\+[0-9A-Za-z.]+)?(?=\x00\x00)"
    return any(
        match.start() > 0 and dll[match.start() - 1] == len(match.group())
        for match in re.finditer(pattern, dll)
    )


def _has_embedded_pdb(dll: bytes) -> bool:
    """True when the PE debug directory has an EmbeddedPortablePdb entry, type 17, whose data starts with MPDB."""
    try:
        if dll[:2] != b"MZ":
            return False
        pe = struct.unpack_from("<I", dll, 0x3C)[0]
        if dll[pe:pe + 4] != b"PE\0\0":
            return False
        sections, optional_size = struct.unpack_from("<H12xH", dll, pe + 6)
        optional = pe + 24
        magic = struct.unpack_from("<H", dll, optional)[0]
        directories = optional + {0x10B: 96, 0x20B: 112}[magic]
        debug_rva, debug_size = struct.unpack_from("<II", dll, directories + 6 * 8)
        table = optional + optional_size
        debug_offset = None
        for index in range(sections):
            virtual_size, virtual_address, raw_size, raw_pointer = struct.unpack_from("<IIII", dll, table + index * 40 + 8)
            if virtual_address <= debug_rva < virtual_address + max(virtual_size, raw_size):
                debug_offset = raw_pointer + debug_rva - virtual_address
        if debug_offset is None:
            return False
        for entry in range(debug_size // 28):
            kind, size, _, pointer = struct.unpack_from("<IIII", dll, debug_offset + entry * 28 + 12)
            if kind == 17 and size >= 8 and dll[pointer:pointer + 4] == b"MPDB":
                return True
    except (struct.error, KeyError, IndexError):
        return False
    return False


def _allowed(package: str) -> re.Pattern[str]:
    entries = [entry.replace("{id}", re.escape(package)) for entry in COMMON_ENTRIES]
    if package == SQL_PACKAGE:
        entries.extend(SQL_ENTRIES)
    return re.compile("|".join(f"(?:{entry})" for entry in entries))


def _metadata_problems(package: str, metadata: ET.Element, version: str, names: set[str]) -> list[str]:
    errors: list[str] = []
    found_id = _text(metadata, "id")
    if found_id != package:
        errors.append(f"nuspec id is '{found_id}', expected {package}")
    found_version = _text(metadata, "version")
    if found_version != version:
        errors.append(f"nuspec version is '{found_version}', expected {version}")
    if _text(metadata, "authors") != AUTHORS:
        errors.append(f"authors is '{_text(metadata, 'authors')}', expected {AUTHORS}")
    if not _text(metadata, "description"):
        errors.append("description is empty")

    license_element = _child(metadata, "license")
    if license_element is None or license_element.get("type") != "expression" or (license_element.text or "").strip() != LICENSE:
        errors.append(f"license is not the expression {LICENSE}")
    if _text(metadata, "projectUrl") != PROJECT_URL:
        errors.append(f"projectUrl is '{_text(metadata, 'projectUrl')}', expected {PROJECT_URL}")

    repository = _child(metadata, "repository")
    if repository is None:
        errors.append("repository is missing")
    else:
        if repository.get("type") != "git":
            errors.append(f"repository type is '{repository.get('type')}', expected git")
        if repository.get("url") != REPOSITORY_URL:
            errors.append(f"repository url is '{repository.get('url')}', expected {REPOSITORY_URL}")
        commit = repository.get("commit")
        if commit is not None and not re.fullmatch(r"[0-9a-f]{40}", commit):
            errors.append(f"repository commit '{commit}' is not a full commit hash")

    for element, expected in (("readme", "README.md"), ("icon", "icon.png")):
        declared = _text(metadata, element)
        if declared != expected:
            errors.append(f"nuspec {element} is '{declared}', expected {expected}")
        elif declared not in names:
            errors.append(f"nuspec declares {element} {declared}, but the package root has no {declared}")
    return errors


def _dependency_problems(package: str, metadata: ET.Element, version: str) -> tuple[list[str], list[str]]:
    errors: list[str] = []
    listed: list[str] = []
    dependencies = _child(metadata, "dependencies")
    groups = [] if dependencies is None else [child for child in dependencies if _local(child.tag) == "group"]
    if dependencies is not None and any(_local(child.tag) == "dependency" for child in dependencies):
        errors.append("dependencies are listed outside a target framework group")
    frameworks = [group.get("targetFramework") for group in groups]
    if frameworks != [TARGET_FRAMEWORK]:
        errors.append(f"dependency groups are {frameworks}, expected one for {TARGET_FRAMEWORK}")

    expected = PACKAGES[package]["depends_on"]
    found_internal: set[str] = set()
    for group in groups:
        for dependency in group:
            identity, dependency_version = dependency.get("id", ""), dependency.get("version", "")
            listed.append(f"{identity} {dependency_version}")
            if not dependency_version:
                errors.append(f"dependency {identity} has no version")
            if BUILD_ONLY_DEPENDENCY.search(identity):
                errors.append(f"depends on {identity}, a build-time package that must be PrivateAssets=all")
            if identity.startswith("MagicLink.NET"):
                found_internal.add(identity)
                if identity not in PACKAGES:
                    errors.append(f"depends on {identity}, which is not a package that ships")
                elif identity not in expected:
                    errors.append(f"depends on {identity}, which is not one of its expected MagicLink dependencies")
                if dependency_version not in (version, f"[{version}, )", f"[{version},)"):
                    errors.append(f"depends on {identity} {dependency_version}, expected {version}")
    for missing in sorted(set(expected) - found_internal):
        errors.append(f"does not depend on {missing}")

    errors.extend(_framework_reference_problems(package, metadata))
    return errors, listed


def _framework_reference_problems(package: str, metadata: ET.Element) -> list[str]:
    # NuGet applies a framework reference only to the target framework of its group, so the expected references must be
    # in the net10.0 group, and a reference in any other group, or outside a group, is a problem of its own.
    errors: list[str] = []
    if _child(metadata, "frameworkAssemblies") is not None:
        errors.append("nuspec has frameworkAssemblies, which a net10.0 package does not use")
    by_framework: dict[str, list[str]] = {}
    references = _child(metadata, "frameworkReferences")
    for child in [] if references is None else references:
        if _local(child.tag) != "group":
            errors.append(f"framework reference {child.get('name', '')} is outside a target framework group")
            continue
        framework = child.get("targetFramework", "")
        by_framework.setdefault(framework, []).extend(reference.get("name", "") for reference in child)
    expected = sorted(PACKAGES[package]["frameworks"])
    found = sorted(by_framework.get(TARGET_FRAMEWORK, []))
    if found != expected:
        errors.append(f"framework references for {TARGET_FRAMEWORK} are {found}, expected {expected}")
    for framework, names in sorted(by_framework.items()):
        if framework != TARGET_FRAMEWORK and names:
            errors.append(f"framework references {sorted(names)} are in the group for '{framework}', not {TARGET_FRAMEWORK}")
    return errors


def _content_problems(package: str, archive: zipfile.ZipFile, version: str, sql_scripts: dict[str, bytes]) -> list[str]:
    errors: list[str] = []
    names = set(archive.namelist())
    allowed = _allowed(package)
    for name in sorted(names):
        if name.startswith("/") or ".." in name.split("/"):
            errors.append(f"entry {name} has an unsafe path")
        elif STRAY_FILES.search(name):
            errors.append(f"stray file {name} must not ship")
        elif not allowed.fullmatch(name):
            errors.append(f"unexpected file {name}; add it to the allowlist in inspect_packages.py if it is meant to ship")
        if name.endswith(TEXT_SUFFIXES) and SECRETS.search(archive.read(name)):
            errors.append(f"{name} contains something that looks like a secret")

    if "icon.png" in names:
        icon = archive.getinfo("icon.png")
        if icon.file_size > ICON_LIMIT:
            errors.append(f"icon.png is {icon.file_size} bytes, more than 1 MB")
        if not archive.read("icon.png").startswith(PNG_SIGNATURE):
            errors.append("icon.png is not a PNG image")
    if "README.md" in names and not archive.read("README.md").strip():
        errors.append("README.md is empty")

    dll_name = f"lib/{TARGET_FRAMEWORK}/{package}.dll"
    if dll_name not in names:
        errors.append(f"{dll_name} is missing")
    else:
        dll = archive.read(dll_name)
        if not _has_embedded_pdb(dll):
            errors.append(f"{dll_name} has no embedded portable PDB")
        if not _informational_version_found(dll, version):
            errors.append(f"{dll_name} does not carry the informational version {version}")

    xml_name = f"lib/{TARGET_FRAMEWORK}/{package}.xml"
    if xml_name not in names:
        errors.append(f"{xml_name}, the XML documentation, is missing")
    else:
        try:
            documented = ET.fromstring(archive.read(xml_name)).findtext("assembly/name")
            if documented != package:
                errors.append(f"{xml_name} documents assembly '{documented}', expected {package}")
        except ET.ParseError as exc:
            errors.append(f"{xml_name} is not valid XML: {exc}")

    if package == SQL_PACKAGE:
        packed = {name for name in names if name.startswith("sql/") and name.endswith(".sql")}
        if not sql_scripts:
            errors.append("the repository has no migration scripts to compare with, so their contents were not "
                          "compared; pass --source <repository root>")
        for missing in sorted(set(sql_scripts) - packed):
            errors.append(f"migration script {missing} is missing")
        for extra in sorted(packed - set(sql_scripts)):
            errors.append(f"migration script {extra} is not in the repository")
        for name in sorted(packed & set(sql_scripts)):
            content = archive.read(name)
            if not content.strip():
                errors.append(f"migration script {name} is empty")
            elif content != sql_scripts[name]:
                errors.append(f"migration script {name} differs from its source in the repository")
    return errors


def inspect_package(path: pathlib.Path, package: str, version: str, sql_scripts: dict[str, bytes]) -> tuple[list[str], list[str]]:
    """Returns the problems of one package and the lines of its report."""
    report: list[str] = []
    try:
        with zipfile.ZipFile(path) as archive:
            names = set(archive.namelist())
            nuspec_name = f"{package}.nuspec"
            if nuspec_name not in names:
                return [f"{path.name} has no {nuspec_name}"], report
            try:
                root = ET.fromstring(archive.read(nuspec_name))
            except ET.ParseError as exc:
                return [f"{nuspec_name} is not valid XML: {exc}"], report
            metadata = _child(root, "metadata")
            if metadata is None:
                return [f"{nuspec_name} has no metadata"], report
            errors = _metadata_problems(package, metadata, version, names)
            dependency_errors, dependencies = _dependency_problems(package, metadata, version)
            errors.extend(dependency_errors)
            errors.extend(_content_problems(package, archive, version, sql_scripts))
            size = sum(info.file_size for info in archive.infolist())
            report.append(f"  {len(names)} files, {size} bytes unpacked")
            report.extend(f"  file {name}" for name in sorted(names))
            report.append(f"  depends on {', '.join(dependencies) or 'nothing'}")
            if package == SQL_PACKAGE:
                report.append(f"  migration scripts compared byte for byte with {len(sql_scripts)} repository files"
                              if sql_scripts else "  migration scripts NOT compared: no repository scripts were found")
            return errors, report
    except zipfile.BadZipFile as exc:
        return [f"{path.name} is not a valid package: {exc}"], report


def inspect(directory: pathlib.Path, version: str, sql_scripts: dict[str, bytes] | None = None) -> int:
    sql_scripts = expected_sql_scripts() if sql_scripts is None else sql_scripts
    problems: list[str] = []
    found = {path.name: path for path in directory.glob("*.nupkg")}
    expected = {f"{package}.{version}.nupkg": package for package in PACKAGES}
    for name in sorted(set(found) - set(expected)):
        problems.append(f"{name} is not one of the packages that ship at {version}")
    for name in sorted(set(expected) - set(found)):
        problems.append(f"{name} is missing from {directory}")
    for name in sorted(path.name for path in directory.glob("*.snupkg")):
        problems.append(f"{name}: no symbol packages are expected, the PDB is embedded in the DLL")

    for name, package in expected.items():
        if name not in found:
            continue
        errors, report = inspect_package(found[name], package, version, sql_scripts)
        print(f"{package} {version}: {'OK' if not errors else f'{len(errors)} problem(s)'}")
        for line in report:
            print(line)
        problems.extend(f"{package}: {error}" for error in errors)

    if problems:
        print(f"\n{len(problems)} problem(s) found; nothing may be pushed:")
        for problem in problems:
            print(f"ERROR: {problem}")
        return 1
    print(f"\nAll {len(PACKAGES)} packages at {version} are ready to push.")
    return 0


def main(argv: list[str]) -> int:
    source = REPO_ROOT
    if len(argv) == 4 and argv[2] == "--source":
        source = pathlib.Path(argv[3])
    elif len(argv) != 2:
        print("usage: inspect_packages.py <nupkg directory> <expected version> [--source <repository root>]", file=sys.stderr)
        return 2
    directory = pathlib.Path(argv[0])
    if not directory.is_dir():
        print(f"ERROR: {directory} is not a directory")
        return 1
    return inspect(directory, argv[1], expected_sql_scripts(source))


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
