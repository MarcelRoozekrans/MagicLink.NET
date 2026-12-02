"""Unit tests for inspect_packages.py: tiny fake packages written with zipfile, no dotnet needed.

Run with: python3 -m unittest discover -s tools/release -p "test_inspect_packages.py"
"""
from __future__ import annotations

import contextlib
import io
import pathlib
import struct
import tempfile
import unittest
import zipfile

import inspect_packages

VERSION = "1.2.3"
CORE = "MagicLink.NET"
STORE = "MagicLink.NET.PostgreSql"
SQL_SCRIPTS = {
    "sql/001_create_store.sql": b"CREATE TABLE store (id int);\n",
    "sql/scheduling/001_create_scheduling_jobs.sql": b"CREATE TABLE jobs (id int);\n",
}
PNG = b"\x89PNG\r\n\x1a\n" + b"\x00" * 32


def fake_dll(version: str, *, embedded_pdb: bool = True) -> bytes:
    """A minimal PE32+ image with one section that holds the debug directory and, optionally, an embedded PDB."""
    image = bytearray(0x400)
    image[0:2] = b"MZ"
    struct.pack_into("<I", image, 0x3C, 0x40)
    image[0x40:0x44] = b"PE\0\0"
    optional_size = 112 + 16 * 8
    struct.pack_into("<HH12xH", image, 0x44, 0x8664, 1, optional_size)
    optional = 0x58
    struct.pack_into("<H", image, optional, 0x20B)
    struct.pack_into("<II", image, optional + 112 + 6 * 8, 0x1000, 28)
    section = optional + optional_size
    image[section:section + 8] = b".text\0\0\0"
    struct.pack_into("<IIII", image, section + 8, 0x200, 0x1000, 0x200, 0x200)
    kind = 17 if embedded_pdb else 2
    struct.pack_into("<IIII", image, 0x200 + 12, kind, 12, 0x1000 + 28, 0x200 + 28)
    image[0x200 + 28:0x200 + 40] = (b"MPDB" if embedded_pdb else b"RSDS") + b"\x00" * 8
    # AssemblyInformationalVersion as a custom attribute blob: 01 00, a length-prefixed string, 00 00.
    text = f"{version}+0123456789abcdef0123456789abcdef01234567".encode()
    return bytes(image) + b"\x01\x00" + bytes([len(text)]) + text + b"\x00\x00"


def nuspec(package: str, version: str, *, dependencies: str = "", frameworks: str | None = None) -> str:
    if frameworks is None:
        frameworks = ('<frameworkReferences><group targetFramework="net10.0">'
                      '<frameworkReference name="Microsoft.AspNetCore.App" /></group></frameworkReferences>'
                      if package == CORE else "")
    return (
        '<?xml version="1.0" encoding="utf-8"?>'
        '<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd"><metadata>'
        f"<id>{package}</id><version>{version}</version><authors>Marcel Roozekrans</authors>"
        '<license type="expression">MIT</license><licenseUrl>https://licenses.nuget.org/MIT</licenseUrl>'
        "<icon>icon.png</icon><readme>README.md</readme>"
        "<projectUrl>https://marcelroozekrans.github.io/MagicLink.NET/</projectUrl>"
        "<description>A package.</description>"
        '<repository type="git" url="https://github.com/MarcelRoozekrans/MagicLink.NET" '
        'commit="0123456789abcdef0123456789abcdef01234567" />'
        f'<dependencies><group targetFramework="net10.0">'
        f'<dependency id="OpenIddict.Core" version="7.9.0" exclude="Build,Analyzers" />{dependencies}'
        f"</group></dependencies>{frameworks}"
        "</metadata></package>"
    )


def package_files(package: str, version: str) -> dict[str, bytes]:
    files = {
        "_rels/.rels": b"<Relationships />",
        "[Content_Types].xml": b"<Types />",
        "package/services/metadata/core-properties/nuget.psmdcp": b"<coreProperties />",
        f"{package}.nuspec": nuspec(package, version).encode(),
        "README.md": f"# {package}\n".encode(),
        "icon.png": PNG,
        f"lib/net10.0/{package}.dll": fake_dll(version),
        f"lib/net10.0/{package}.xml": f"<doc><assembly><name>{package}</name></assembly></doc>".encode(),
    }
    if package == STORE:
        files.update(SQL_SCRIPTS)
    return files


def write_package(directory: pathlib.Path, package: str, files: dict[str, bytes | None], version: str = VERSION) -> None:
    with zipfile.ZipFile(directory / f"{package}.{version}.nupkg", "w") as archive:
        for name, content in files.items():
            if content is not None:
                archive.writestr(name, content)


class InspectPackagesTests(unittest.TestCase):
    def setUp(self) -> None:
        self._temp = tempfile.TemporaryDirectory()
        self.addCleanup(self._temp.cleanup)
        self.directory = pathlib.Path(self._temp.name)

    def run_inspection(self, **changes: dict[str, bytes | None]) -> tuple[int, str]:
        """Writes the good pair, applies per-package changes keyed core or store, and runs the inspection."""
        for key, package in (("core", CORE), ("store", STORE)):
            files = package_files(package, VERSION)
            files.update(changes.get(key, {}))
            write_package(self.directory, package, files)
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            code = inspect_packages.inspect(self.directory, VERSION, SQL_SCRIPTS)
        return code, output.getvalue()

    def assert_fails(self, expected: str, **changes: dict[str, bytes | None]) -> None:
        code, output = self.run_inspection(**changes)
        self.assertEqual(code, 1, output)
        self.assertIn(expected, output)

    def test_good_pair_passes(self) -> None:
        code, output = self.run_inspection()
        self.assertEqual(code, 0, output)
        self.assertIn("ready to push", output)

    def test_missing_icon(self) -> None:
        self.assert_fails("MagicLink.NET: nuspec declares icon icon.png, but the package root has no icon.png",
                          core={"icon.png": None})

    def test_icon_that_is_not_a_png(self) -> None:
        self.assert_fails("MagicLink.NET: icon.png is not a PNG image", core={"icon.png": b"GIF89a not a png"})

    def test_icon_larger_than_one_megabyte(self) -> None:
        self.assert_fails("icon.png is 1048577 bytes, more than 1 MB",
                          core={"icon.png": PNG + b"\x00" * (1024 * 1024 + 1 - len(PNG))})

    def test_wrong_version_in_nuspec(self) -> None:
        self.assert_fails("MagicLink.NET: nuspec version is '9.9.9', expected 1.2.3",
                          core={f"{CORE}.nuspec": nuspec(CORE, "9.9.9").encode()})

    def test_dll_built_with_another_version(self) -> None:
        self.assert_fails("does not carry the informational version 1.2.3",
                          core={f"lib/net10.0/{CORE}.dll": fake_dll("11.2.3")})

    def test_empty_readme(self) -> None:
        self.assert_fails("MagicLink.NET.PostgreSql: README.md is empty", store={"README.md": b"  \n"})

    def test_missing_sql_scripts(self) -> None:
        self.assert_fails("migration script sql/001_create_store.sql is missing",
                          store={"sql/001_create_store.sql": None})

    def test_unexpected_file(self) -> None:
        self.assert_fails("unexpected file lib/net10.0/Extra.dll", core={"lib/net10.0/Extra.dll": b"MZ"})

    def test_stray_file(self) -> None:
        self.assert_fails("stray file content/appsettings.Development.json must not ship",
                          core={"content/appsettings.Development.json": b"{}"})

    def test_secret_in_a_text_file(self) -> None:
        self.assert_fails("README.md contains something that looks like a secret",
                          core={"README.md": b"-----BEGIN RSA PRIVATE KEY-----\n"})

    def test_extra_package_id(self) -> None:
        write_package(self.directory, "MagicLink.NET.Host", package_files("MagicLink.NET.Host", VERSION))
        self.assert_fails("MagicLink.NET.Host.1.2.3.nupkg is not one of the packages that ship at 1.2.3")

    def test_missing_package(self) -> None:
        self.run_inspection()
        (self.directory / f"{STORE}.{VERSION}.nupkg").unlink()
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            code = inspect_packages.inspect(self.directory, VERSION, SQL_SCRIPTS)
        self.assertEqual(code, 1)
        self.assertIn(f"{STORE}.{VERSION}.nupkg is missing", output.getvalue())

    def test_missing_xml_documentation(self) -> None:
        self.assert_fails(f"lib/net10.0/{CORE}.xml, the XML documentation, is missing",
                          core={f"lib/net10.0/{CORE}.xml": None})

    def test_dll_without_embedded_pdb(self) -> None:
        self.assert_fails("has no embedded portable PDB",
                          core={f"lib/net10.0/{CORE}.dll": fake_dll(VERSION, embedded_pdb=False)})

    def test_dependency_on_a_package_that_does_not_ship(self) -> None:
        spec = nuspec(STORE, VERSION, dependencies='<dependency id="MagicLink.NET.Host" version="1.2.3" />')
        self.assert_fails("depends on MagicLink.NET.Host, which is not a package that ships",
                          store={f"{STORE}.nuspec": spec.encode()})

    def test_dependency_on_a_source_generator(self) -> None:
        spec = nuspec(STORE, VERSION, dependencies='<dependency id="ZeroAlloc.ORM.Generator" version="2.16.1" />')
        self.assert_fails("depends on ZeroAlloc.ORM.Generator, a build-time package",
                          store={f"{STORE}.nuspec": spec.encode()})

    def test_every_problem_is_listed_at_once(self) -> None:
        code, output = self.run_inspection(core={"icon.png": None}, store={"README.md": b""})
        self.assertEqual(code, 1)
        self.assertIn("MagicLink.NET: nuspec declares icon", output)
        self.assertIn("MagicLink.NET.PostgreSql: README.md is empty", output)
        self.assertIn("2 problem(s) found", output)

    def test_source_option_compares_with_that_checkout(self) -> None:
        self.run_inspection()
        source = self.directory / "checkout"
        for script, content in {**SQL_SCRIPTS, "sql/002_add_column.sql": b"SELECT 1;\n"}.items():
            folder, name = script.rsplit("/", 1)
            target = source / inspect_packages.SQL_SOURCES[folder + "/"] / name
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(content)
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            code = inspect_packages.main([str(self.directory), VERSION, "--source", str(source)])
        self.assertEqual(code, 1)
        self.assertIn("migration script sql/002_add_column.sql is missing", output.getvalue())
        self.assertIn("compared byte for byte with 3 repository files", output.getvalue())
        self.assertNotIn("differs from its source", output.getvalue())

    def test_replaced_migration_with_the_same_name(self) -> None:
        self.assert_fails("migration script sql/001_create_store.sql differs from its source in the repository",
                          store={"sql/001_create_store.sql": b"SELECT 1;"})

    def test_migration_with_other_line_endings(self) -> None:
        # The repository stores LF and the pack copies bytes, so a CRLF copy is a different file.
        self.assert_fails("migration script sql/001_create_store.sql differs from its source in the repository",
                          store={"sql/001_create_store.sql": b"CREATE TABLE store (id int);\r\n"})

    def test_without_repository_scripts_contents_are_not_compared(self) -> None:
        for package in (CORE, STORE):
            write_package(self.directory, package, package_files(package, VERSION))
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            code = inspect_packages.inspect(self.directory, VERSION, {})
        self.assertEqual(code, 1)
        self.assertIn("migration scripts NOT compared", output.getvalue())
        self.assertIn("so their contents were not compared", output.getvalue())

    def test_framework_reference_only_in_another_target_group(self) -> None:
        frameworks = ('<frameworkReferences><group targetFramework="net10.0" />'
                      '<group targetFramework="net10.0-windows">'
                      '<frameworkReference name="Microsoft.AspNetCore.App" /></group></frameworkReferences>')
        code, output = self.run_inspection(core={f"{CORE}.nuspec": nuspec(CORE, VERSION, frameworks=frameworks).encode()})
        self.assertEqual(code, 1, output)
        self.assertIn("MagicLink.NET: framework references for net10.0 are [], expected ['Microsoft.AspNetCore.App']", output)
        self.assertIn("are in the group for 'net10.0-windows', not net10.0", output)

    def test_framework_reference_outside_a_group(self) -> None:
        frameworks = '<frameworkReferences><frameworkReference name="Microsoft.AspNetCore.App" /></frameworkReferences>'
        self.assert_fails("framework reference Microsoft.AspNetCore.App is outside a target framework group",
                          core={f"{CORE}.nuspec": nuspec(CORE, VERSION, frameworks=frameworks).encode()})

    def test_framework_reference_on_the_store_package(self) -> None:
        frameworks = ('<frameworkReferences><group targetFramework="net10.0">'
                      '<frameworkReference name="Microsoft.AspNetCore.App" /></group></frameworkReferences>')
        self.assert_fails("MagicLink.NET.PostgreSql: framework references for net10.0 are ['Microsoft.AspNetCore.App'], expected []",
                          store={f"{STORE}.nuspec": nuspec(STORE, VERSION, frameworks=frameworks).encode()})

    def test_repository_scripts_are_found(self) -> None:
        # The default comparison reads the scripts from the repository, so it must find the store's first migration.
        scripts = inspect_packages.expected_sql_scripts()
        self.assertIn("sql/001_create_store.sql", scripts)
        self.assertTrue(scripts["sql/001_create_store.sql"].strip())


if __name__ == "__main__":
    unittest.main()
