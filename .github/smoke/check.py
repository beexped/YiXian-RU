"""Exercise the published installer in an isolated synthetic folder."""
import hashlib
from pathlib import Path
import subprocess
import sys

root = Path("fixture").resolve()
exe = sys.argv[1:]
bundle, = list(root.rglob("*.bundle"))


def digest():
    return hashlib.sha256(bundle.read_bytes()).digest()


def run(option, expected=0):
    proc = subprocess.run([*exe, str(root)], input=f"{option}\n", encoding="utf-8",
                          capture_output=True, timeout=90)
    print(proc.stdout, proc.stderr)
    if proc.returncode != expected:
        raise RuntimeError(f"option {option} returned {proc.returncode}, expected {expected}")
    return proc.stdout


before = digest()
assert "Режим проверки" in run(4)
assert digest() == before
for mode in (1, 3):
    assert "Готово" in run(mode)
    installed = digest()
    assert installed != before
    assert "уже установлен" in run(mode, 1)
    assert digest() == installed
    assert "Восстановлены" in run(2)
    assert digest() == before
print("PASS: preview, Cyrillic, transliteration, duplicate install, byte-for-byte restore")
