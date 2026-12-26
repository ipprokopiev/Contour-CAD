"""Build the portable Windows release archive from a clean publish directory."""
import hashlib
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET
import zipfile


def package(source, output):
    version = ET.parse(Path(__file__).with_name("Contour.csproj")).findtext("PropertyGroup/Version")
    if not re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+", version):
        raise ValueError("Expected X.Y.Z")
    required = ("Contour.exe", "Contour.dll", "Contour.runtimeconfig.json", "Contour.deps.json",
                "runtime/python.exe", "Examples/Cube20.contour9", "kernel.py", "Readme-BG.txt",
                "Components.txt", "runtime/LICENSE.txt", "runtime/Apache-2.0.txt",
                "runtime/LICENSE_LGPL_21.txt", "runtime/OCCT_LGPL_EXCEPTION.txt")
    for item in required:
        if not (source/item).is_file():
            raise FileNotFoundError(item)
    archive = output / f"Contour-CAD-{version}-win-x64.zip"
    with zipfile.ZipFile(archive, "x", zipfile.ZIP_DEFLATED, compresslevel=5) as z:
        for path in sorted(source.rglob("*")):
            rel = path.relative_to(source)
            if not path.is_file() or "__pycache__" in rel.parts:
                continue
            if path.name in {"direct_url.json", "DELVEWHEEL"} or path.suffix in {".pdb", ".pyc"}:
                continue
            if rel.parts[0] not in {"runtime", "Examples"} and str(rel) not in required and str(rel) not in {
                "assembly.py", "features.py", "drawing.py", "metal.py", "CAM-0.8.txt", "Parameters-0.5-BG.txt",
                "Ламарина-0.7.txt", "Операции-0.4.txt", "Сглобки-0.6.txt"
            }:
                raise ValueError(f"Unexpected file {rel}")
            z.write(path, f"Contour-{version}/{rel.as_posix()}")
    with zipfile.ZipFile(archive) as z:
        if z.testzip() is not None:
            raise ValueError("ZIP verification failed")
        print(len(z.namelist()), "files")
    digest = hashlib.sha256(archive.read_bytes()).hexdigest()
    archive.with_suffix(".zip.sha256").write_text(f"{digest}  {archive.name}\n", encoding="ascii")
    print(archive, digest)


if __name__ == "__main__":
    package(Path(sys.argv[1]), Path(sys.argv[2]))
