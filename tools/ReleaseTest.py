"""Exercise the actual release selector with different local build and distribution files."""
from pathlib import Path
from tempfile import TemporaryDirectory
import shutil
import PackRelease as pack

source = pack.base
with TemporaryDirectory(dir=source / "build") as temp:
    root = Path(temp)
    shutil.copytree(source / "src", root / "src")
    shutil.copytree(source / "assets", root / "assets")
    shutil.copyfile(source / "Build.ps1", root / "Build.ps1")
    stage = root / "build"
    stage.mkdir()
    for name in ["Rossi.exe", "Rossi.sha256", "Install.ps1", "使用说明.txt", "Rossi.inputs.json"]:
        if (source / "build" / name).exists():
            shutil.copyfile(source / "build" / name, stage / name)
    for folder in ["Windows", "bin"]:
        old = root / folder
        old.mkdir()
        for name in ["Install.ps1", "使用说明.txt"]:
            shutil.copyfile(stage / name, old / name)
        (old / "Rossi.exe").write_bytes(b"previous release")
        (old / "Rossi.sha256").write_text(pack.digest(old / "Rossi.exe") + "  Rossi.exe")
    pack.base = root
    bundle = pack.portable()
    assert bundle["Rossi.exe"] == (stage / "Rossi.exe").read_bytes(), "packed a previous release"
    assert set(bundle) == {"Rossi.exe", "Rossi.sha256", "Install.ps1", "使用说明.txt"}
    print("PASS release uses the four build outputs even with old distribution folders")
    for path in [root / "src" / "ClockState.cs", stage / "Rossi.exe", stage / "使用说明.txt"]:
        original = path.read_bytes()
        path.write_bytes(original + b"changed")
        try:
            pack.portable()
        except (ValueError, AssertionError):
            print("PASS refuses stale or modified", path.name)
        else:
            raise AssertionError("accepted mismatched file " + path.name)
        path.write_bytes(original)
