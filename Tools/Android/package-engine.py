import io
import json
from pathlib import Path
import sys
from xml.etree import ElementTree
from zipfile import ZIP_DEFLATED, ZipFile


engine = Path(sys.argv[1]).resolve()
output = Path(sys.argv[2]).resolve()
version = ElementTree.parse(engine / "MSBuild" / "Robust.Engine.Version.props").findtext(".//Version")
if output.name != f"Robust.Android.{version}.zip":
    raise SystemExit(f"Use Robust.Android.{version}.zip as the output filename")

binary_root = engine / "bin" / "Client"
files = {path.name: path for path in binary_root.iterdir() if path.suffix in {".dll", ".pdb"}}
required = {"Robust.Client.dll", "Robust.Shared.dll", "Robust.Shared.Maths.dll", "Robust.LoaderApi.dll"}
if missing := required - files.keys():
    raise SystemExit(f"Engine build is missing {sorted(missing)}")
if b"AndroidEngineResourcesPath\0" not in files["Robust.Shared.dll"].read_bytes():
    raise SystemExit("Engine build is missing the Android dynamic resource entry point")

assets = json.loads((engine / "Robust.Client" / "obj" / "project.assets.json").read_text(encoding="utf-8-sig"))
for dependency in ("Arch.LowLevel", "SpaceWizards.NetSerializer"):
    library_id, library = next(
        (key, value)
        for key, value in assets["libraries"].items()
        if key.split("/")[0].lower() == dependency.lower()
    )
    runtime = next(
        path
        for target in assets["targets"].values()
        for path in target.get(library_id, {}).get("runtime", {})
        if Path(path).name == f"{dependency}.dll"
    )
    files[f"{dependency}.dll"] = next(
        candidate
        for folder in assets["packageFolders"]
        if (candidate := Path(folder) / library["path"] / runtime).is_file()
    )

resources = io.BytesIO()
resource_root = engine / "Resources"
with ZipFile(resources, "w", ZIP_DEFLATED) as archive:
    for path in sorted(resource_root.rglob("*")):
        relative = path.relative_to(resource_root)
        if path.is_file() and all(not part.startswith(".") for part in relative.parts):
            archive.write(path, relative.as_posix())

output.parent.mkdir(parents=True, exist_ok=True)
with ZipFile(output, "w", ZIP_DEFLATED) as archive:
    for name, path in sorted(files.items()):
        archive.write(path, name)
    archive.writestr("resources.zip", resources.getvalue())

with ZipFile(output) as archive:
    if corrupted := archive.testzip():
        raise SystemExit(f"Invalid ZIP entry {corrupted}")

print(f"Packed RobustToolbox {version} into {output}")
