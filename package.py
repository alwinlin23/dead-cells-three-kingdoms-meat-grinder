"""Package the compiled mod as a local DCCM install and Workshop content."""

from __future__ import annotations

import argparse
import json
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile


ROOT = Path(__file__).resolve().parent


def package(dll: Path, output: Path | None) -> None:
    manifest_path = ROOT / "modinfo.json"
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    binary = dll.read_bytes()
    if not binary.startswith(b"MZ") or b"BSJB" not in binary or dll.name not in manifest["assemblies"]:
        raise ValueError(f"{dll} is not the compiled MeatGrinder assembly")

    if output is None:
        output = ROOT / f"dist/PGG-Meat-Grinder-v{manifest['version']}.zip"
    output.parent.mkdir(parents=True, exist_ok=True)
    candidate = output.with_suffix(".tmp")
    with ZipFile(candidate, "w", compression=ZIP_DEFLATED) as archive:
        archive.writestr("MeatGrinder/MeatGrinder.dll", binary)
        archive.write(manifest_path, "MeatGrinder/modinfo.json")
        archive.write(ROOT / "README.md", "README.md")
        source_files = [
            *sorted(ROOT.glob("*.cs")), ROOT / "MeatGrinder.csproj",
            ROOT / "package.py", ROOT / "README.md", manifest_path,
            *sorted((ROOT / "tests").glob("*.cs")), *sorted((ROOT / "tests").glob("*.csproj")),
        ]
        for source in source_files:
            archive.write(source, Path("Source") / source.relative_to(ROOT))
    with ZipFile(candidate) as archive:
        if archive.testzip() is not None:
            raise ValueError("The release archive did not pass its checksum check")
    candidate.replace(output)
    print(output.resolve())


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("dll", type=Path)
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    package(args.dll, args.output)
