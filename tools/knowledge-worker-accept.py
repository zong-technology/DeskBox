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

    for i in range(205):
        (Path(directory) / ("batch-" + format(i, "03d") + ".txt")).write_text(
            "PaginationMarker fixture " + str(i), encoding="utf-8")
    request = {"op": "search", "root": directory, "keyword": "PaginationMarker", "limit": "300", "excluded_roots": "[]"}
    pages = []
    for _ in range(4):
        response = worker.search(request)
        page = json.loads(response["Text"])
        assert response.get("Ok") and page["Scanned"] <= worker.MAX_SEARCH_FILES, response
        pages.extend(page["Hits"])
        if not page["Incomplete"]:
            break
        assert page["NextCursor"], page
        request["cursor"] = page["NextCursor"]
    assert len(pages) == 205, len(pages)
    assert len({hit["Path"] for hit in pages}) == 205, "duplicate results across pages"
    print("PASS bounded cursor paging · all 205 local matches returned once")
    try:
        worker.search(dict(request, cursor="../outside.txt"))
        raise AssertionError("parent traversal cursor should fail")
    except ValueError as error:
        assert "续页位置无效" in str(error), str(error)
    print("PASS traversal cursor rejected")

    small = Path(directory) / "small"
    small.mkdir()
    for i in range(3):
        (small / (str(i) + ".txt")).write_text("ShortLimitMarker " + str(i), encoding="utf-8")
    response = worker.search({"op": "search", "root": str(small), "keyword": "ShortLimitMarker", "limit": "1", "excluded_roots": "[]"})
    page = json.loads(response["Text"])
    assert page["HitsTruncated"] and not page["Incomplete"] and not page["NextCursor"] and len(page["Hits"]) == 1, page
    print("PASS hit truncation is explicit and carries no skipping cursor")
print("PASS UTF-8 BOM JSON pipe request · local source citation · SHA-256")
