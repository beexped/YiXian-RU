"""Export or rebuild Yi Xian RU's offline dictionary, Python 3."""
import gzip, io, json, struct, sys
from pathlib import Path
src, target = Path("ru.gz"), Path("russian.json")
if sys.argv[1:] == ["export"]:
    table = {}
    with gzip.open(src, "rb") as stream:
        while key := stream.read(16):
            size, = struct.unpack("<i", stream.read(4))
            table[key.hex()] = stream.read(size).decode("utf-8")
    target.write_text(json.dumps(table,ensure_ascii=False,indent=2),encoding="utf-8")
elif sys.argv[1:] == ["import"]:
    table = json.loads(target.read_text(encoding="utf-8-sig"))
    result = io.BytesIO()
    for key, text in table.items():
        key = bytes.fromhex(key)
        data = text.encode("utf-8")
        if len(key)!=16 or not 0<len(data)<2000000:
            raise ValueError("Invalid key or text length")
        result.write(key+struct.pack("<i",len(data))+data)
    src.write_bytes(gzip.compress(result.getvalue(),mtime=0))
else:
    raise SystemExit("python dictionary.py [export|import]")
print(len(table))
