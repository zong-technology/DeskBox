import importlib.util
import io
import json
from pathlib import Path
import sys
import tempfile

WORKER_PATH = Path(__file__).resolve().parents[1] / "skills" / "documents" / "worker.py"
spec = importlib.util.spec_from_file_location("deskbox_document_worker", WORKER_PATH)
worker = importlib.util.module_from_spec(spec)
spec.loader.exec_module(worker)

with tempfile.TemporaryDirectory(prefix="deskbox-knowledge-bom-") as directory:
    source = Path(directory) / "fixture.txt"
    source.write_text("温度联锁校验\n报警确认", encoding="utf-8")
    request = {"op": "search", "root": directory, "keyword": "温度 联锁", "limit": "10", "excluded_roots": "[]"}
    original_stdin = sys.stdin
    try:
        sys.stdin = io.StringIO("\ufeff" + json.dumps(request, ensure_ascii=False))
        response = worker.main()
    finally:
        sys.stdin = original_stdin
    assert response.get("Ok"), response
    result = json.loads(response["Text"])
    assert len(result.get("Hits", [])) == 1, result
    assert result["Hits"][0]["Source"] == "[行 1]", result
    assert len(result["Hits"][0]["Sha256"]) == 64, result
print("PASS UTF-8 BOM JSON pipe request · local source citation · SHA-256")
