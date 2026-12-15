"""Check package identities, presentation metadata and symbol pairs before upload."""

import sys
import xml.etree.ElementTree as ET
from pathlib import Path
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parents[1]
LOGO = (ROOT / "res/unio.png").read_bytes()
LOGO_URL = "https://raw.githubusercontent.com/BenjaminAbt/Unio/main/res/unio.png"
EXPECTED = {
    "Unio",
    "Unio.Types",
    "Unio.Extensions",
    "Unio.Extensions.Validations",
    "Unio.Serialization.SystemTextJson",
    "Unio.Serialization.MemoryPack",
    "Unio.Persistence.EntityFrameworkCore",
    "Unio.AspNetCore",
    "Unio.Web.OpenApi",
    "Unio.Telemetry.Metrics",
    "Unio.Telemetry.OpenTelemetry",
    "Unio.Testing",
    "Unio.SourceGenerator",
    "Unio.Analyzers",
}


def verify(path: Path, version: str) -> str:
    with ZipFile(path) as archive:
        manifests = [name for name in archive.namelist() if name.endswith(".nuspec") and "/" not in name]
        if len(manifests) != 1:
            raise ValueError(f"{path}: expected one root manifest, found {manifests}")
        metadata = ET.fromstring(archive.read(manifests[0])).find("{*}metadata")
        if metadata is None:
            raise ValueError(f"{path}: missing package metadata")
        package = metadata.findtext("{*}id")
        if package not in EXPECTED or metadata.findtext("{*}version") != version:
            raise ValueError(f"{path}: unexpected package ID or version, expected a Unio package at {version}")
        if path.name != f"{package}.{version}{path.suffix}":
            raise ValueError(f"{path}: filename does not match package ID {package} and version {version}")
        if path.suffix == ".snupkg":
            return package

        for field, expected in {
            "title": package,
            "license": "MIT",
            "icon": "unio.png",
            "iconUrl": LOGO_URL,
            "readme": "readme.md",
        }.items():
            if metadata.findtext("{*}" + field) != expected:
                raise ValueError(f"{path}: expected {field} to be {expected}")
        for field in ("description", "tags", "authors", "projectUrl"):
            if not metadata.findtext("{*}" + field, "").strip():
                raise ValueError(f"{path}: missing {field}")
        for name in ("unio.png", "readme.md"):
            if archive.namelist().count(name) != 1:
                raise ValueError(f"{path}: expected one {name} at the package root")
        if archive.read("unio.png") != LOGO:
            raise ValueError(f"{path}: icon differs from res/unio.png")
        readme = archive.read("readme.md").decode("utf-8-sig")
        if not readme or readme.splitlines()[0] != f"# {package}":
            raise ValueError(f"{path}: readme heading must match the package ID")
        if LOGO_URL not in readme:
            raise ValueError(f"{path}: missing readme logo")
        for dependency in metadata.iterfind(".//{*}dependency"):
            name = dependency.attrib["id"]
            if name.startswith("Unio.") and name not in EXPECTED:
                raise ValueError(f"{path}: unknown Unio dependency {name}")
        return package


if __name__ == "__main__":
    folder, version = sys.argv[1:]
    for suffix in (".nupkg", ".snupkg"):
        found = {verify(path, version) for path in Path(folder).glob("*" + suffix)}
        if found != EXPECTED:
            sys.exit(f"Missing {suffix} packages: {sorted(EXPECTED - found)}")
        print(f"Verified {len(found)} {suffix} packages for version {version}")
