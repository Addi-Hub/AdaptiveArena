"""Verify the model files bundled with this checkout (standard library only)."""
import hashlib,json
from pathlib import Path

def verify(root):
    root=Path(root).resolve()
    manifest=json.loads((root/'models/manifest.json').read_text(encoding='utf8'))
    for name,expected in manifest['files'].items():
        path=(root/name).resolve()
        if not path.is_relative_to(root):raise ValueError('Model path escapes checkout')
        if path.stat().st_size!=expected['bytes'] or hashlib.sha256(path.read_bytes()).hexdigest()!=expected['sha256']:
            raise ValueError('Model checksum mismatch: '+name)
    return len(manifest['files'])

if __name__=='__main__':
    print(f"Verified {verify(Path(__file__).resolve().parents[1])} packaged model files.")
