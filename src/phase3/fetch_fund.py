# -*- coding: utf-8 -*-
"""第三阶段：基金数据采集器（只抓原始 JSON，不写库）。

数据落盘：
  <RAW_DIR>/funds/rank_0001.json     基金排行分页（全市场清单、净值、收益、规模）
  <RAW_DIR>/funds/info_0001.json     批量净值校准（有 A 股持仓的基金）
  <RAW_DIR>/funds/detail_<code>.json 基金档案（全称、公司、经理、基准、策略）
  <RAW_DIR>/funds/nav_<code>.json    净值历史序列
  <RAW_DIR>/funds/fetch_log.json     采集汇总（total / ok / fail）

清洗、解析、写 MySQL 由 .NET 10 服务负责（/api/fund/import）。

用法：
  python src/phase3/fetch_fund.py --sample
  python src/phase3/fetch_fund.py --throttle 0.05 --workers 8
  python src/phase3/fetch_fund.py --mode rank
  python src/phase3/fetch_fund.py --mode detail --detail-limit 0   # 0 表示全部有持仓基金
依赖：仅 Python 标准库。
"""
import argparse
import concurrent.futures
import gzip
import json
import os
import pathlib
import random
import sys
import sys
import threading
import time
import urllib.parse
import urllib.request
from datetime import datetime

ROOT = pathlib.Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "src"))
from collection_http import RequestPacer, UpstreamLimited
PACER = RequestPacer(0.5)
RAW_DIR = pathlib.Path(os.environ.get("STOCK_ANALYSIS_RAW_DIR", ROOT / "data" / "raw"))
OUT_DIR = RAW_DIR / "funds"
CODES_FILE = RAW_DIR / "fund_codes.json"

API = "https://fundmobapi.eastmoney.com/FundMNewApi/"
COMMON = {"plat": "Android", "product": "EFund", "deviceid": "1", "Version": "1"}
# 东财移动端网关对带 AppleWebKit/Windows 字样的长 UA 返回 ErrCode 61136403「网络繁忙」，
# 实测短 UA 正常；这是请求头风控而非限频，故固定使用短 UA。
UA = "Mozilla/5.0"
PAGE_SIZE = 30
INFO_BATCH = 40
NAV_PAGE_SIZE = 100

_rate_lock = threading.Lock()
_last_call = [0.0]
_throttle = 0.05
_print_lock = threading.Lock()
_progress = [0, 0]
_failures = []

def record_failure(message):
    with _print_lock:
        _failures.append(message)


def log(msg):
    print("[%s] %s" % (datetime.now().strftime("%H:%M:%S"), msg), flush=True)


def progress(step=1):
    with _print_lock:
        _progress[0] += step
        print("__PROGRESS__ %d/%d" % (_progress[0], _progress[1]), flush=True)


def set_total(total):
    with _print_lock:
        _progress[1] = max(total, _progress[0])
        print("__PROGRESS__ %d/%d" % (_progress[0], _progress[1]), flush=True)


def get_json(endpoint, params, retries=3):
    full = API + endpoint + "?" + urllib.parse.urlencode({**COMMON, **params})
    for attempt in range(retries + 1):
        try:
            PACER.wait()
            req = urllib.request.Request(full, headers={
                "User-Agent": UA,
                "Referer": "https://fund.eastmoney.com/",
                "Accept": "application/json, text/plain, */*",
                "Accept-Encoding": "gzip",
            })
            with urllib.request.urlopen(req, timeout=25) as resp:
                raw = resp.read()
            if raw[:2] == b"\x1f\x8b":
                raw = gzip.decompress(raw)
            data = json.loads(raw.decode("utf-8", "replace"))
            if str(data.get("ErrCode")) == "61136403":
                PACER.stop("基金数据源返回网络繁忙，已停止本批次请求，请稍后重试")
            if data.get("ErrCode") not in (0, "0", None):
                raise RuntimeError("ErrCode %s: %s" % (data.get("ErrCode"), data.get("ErrMsg")))
            return data, full
        except UpstreamLimited:
            raise
        except Exception as ex:
            PACER.handle(ex)
            print("__TRACE__ 基金接口 %s 请求失败，尝试 %d/%d：%s" %
                  (endpoint, attempt + 1, retries + 1, str(ex)[:150]), flush=True)
            if attempt == retries:
                raise RuntimeError("request failed %s: %s" % (full[:120], ex))
            time.sleep(0.6 * (attempt + 1) + random.random() * 0.4)
    raise RuntimeError("unreachable")


def write_json(path, kind, data, url, extra=None):
    envelope = {
        "kind": kind,
        "source": "eastmoney FundMNewApi",
        "url": url,
        "fetched_at": datetime.now().astimezone().isoformat(timespec="seconds"),
        "data": data,
    }
    if extra:
        envelope.update(extra)
    tmp = path.with_suffix(".tmp")
    tmp.write_text(json.dumps(envelope, ensure_ascii=False), encoding="utf-8")
    tmp.replace(path)


def fetch_rank(pages, workers):
    def one(page):
        data, url = get_json("FundMNRank", {"pageIndex": page, "pageSize": PAGE_SIZE})
        if not data.get("Datas"):
            raise RuntimeError("empty rank page %d" % page)
        write_json(OUT_DIR / ("rank_%04d.json" % page), "rank", data, url)
        return len(data["Datas"])

    with concurrent.futures.ThreadPoolExecutor(max_workers=workers) as pool:
        futures = {pool.submit(one, p): p for p in range(1, pages + 1)}
        total_rows = 0
        for fut in concurrent.futures.as_completed(futures):
            try:
                total_rows += fut.result()
            except Exception as ex:
                record_failure("rank %s: %s" % (futures[fut], ex))
                log("rank page %s failed: %s" % (futures[fut], ex))
            finally:
                progress()
    log("rank done: %d pages, %d rows" % (pages, total_rows))
    return total_rows


def load_rank_codes():
    """汇总分页文件，按规模倒序返回 [(code, short_name, end_nav)]。"""
    rows = []
    for path in sorted(OUT_DIR.glob("rank_*.json")):
        try:
            data = json.loads(path.read_text(encoding="utf-8")).get("data", {})
            for item in data.get("Datas") or []:
                try:
                    size = float(item.get("ENDNAV") or 0)
                except (TypeError, ValueError):
                    size = 0.0
                rows.append((str(item.get("FCODE") or ""), item.get("SHORTNAME") or "", size))
        except Exception as ex:
            log("read %s failed: %s" % (path.name, ex))
    seen = set()
    unique = []
    for code, name, size in rows:
        if code and code not in seen:
            seen.add(code)
            unique.append((code, name, size))
    unique.sort(key=lambda x: -x[2])
    return unique


def load_holding_codes():
    """API 侧导出的「有 A 股持仓的基金代码」清单；不存在时回退到全市场排行。"""
    if not CODES_FILE.exists():
        return None
    try:
        data = json.loads(CODES_FILE.read_text(encoding="utf-8"))
        codes = [str(x) for x in (data.get("codes") or []) if x]
        log("holding codes: %d" % len(codes))
        return codes
    except Exception as ex:
        log("read fund_codes.json failed: %s" % ex)
        return None


def fetch_info(codes, workers):
    batches = [codes[i:i + INFO_BATCH] for i in range(0, len(codes), INFO_BATCH)]

    def one(index, batch):
        data, url = get_json("FundMNFInfo", {"Fcodes": ",".join(batch), "pageIndex": 1,
                                            "pageSize": INFO_BATCH * 2})
        write_json(OUT_DIR / ("info_%04d.json" % (index + 1)), "info", data, url)
        return len(data.get("Datas") or [])

    with concurrent.futures.ThreadPoolExecutor(max_workers=workers) as pool:
        futures = {pool.submit(one, i, b): i for i, b in enumerate(batches)}
        for fut in concurrent.futures.as_completed(futures):
            try:
                fut.result()
            except Exception as ex:
                record_failure("info %s: %s" % (futures[fut], ex))
                log("info batch %s failed: %s" % (futures[fut], ex))
            finally:
                progress()
    return len(batches)


def fetch_detail(codes, workers):
    def one(code):
        data, url = get_json("FundMNDetailInformation", {"FCODE": code})
        write_json(OUT_DIR / ("detail_%s.json" % code), "detail", data, url,
                   {"fund_code": code})
        return 1

    return run_by_code("detail", codes, one, workers)


def fetch_nav(codes, workers, nav_limit):
    def one(code):
        data, url = get_json("FundMNHisNetList", {"FCODE": code, "pageIndex": 1,
                                                  "pageSize": nav_limit})
        write_json(OUT_DIR / ("nav_%s.json" % code), "nav", data, url,
                   {"fund_code": code})
        return len(data.get("Datas") or [])

    return run_by_code("nav", codes, one, workers)


def run_by_code(name, codes, func, workers):
    ok = 0
    with concurrent.futures.ThreadPoolExecutor(max_workers=workers) as pool:
        futures = {pool.submit(func, code): code for code in codes}
        for fut in concurrent.futures.as_completed(futures):
            try:
                fut.result()
                ok += 1
            except Exception as ex:
                record_failure("%s %s: %s" % (name, futures[fut], ex))
                log("%s %s failed: %s" % (name, futures[fut], ex))
            finally:
                progress()
    log("%s done: %d/%d" % (name, ok, len(codes)))
    return ok


def main():
    global _throttle
    ap = argparse.ArgumentParser(description="基金数据采集（只落原始 JSON）")
    ap.add_argument("--mode", choices=["all", "rank", "info", "detail", "nav"], default="all")
    ap.add_argument("--throttle", type=float, default=0.05, help="全局请求最小间隔（秒）")
    ap.add_argument("--workers", type=int, default=8)
    ap.add_argument("--rank-pages", type=int, default=0, help="排行页数，0 表示按 TotalCount 全量")
    ap.add_argument("--detail-limit", type=int, default=500, help="档案/净值采集只数，0 表示全部有持仓基金")
    ap.add_argument("--nav-limit", type=int, default=100, help="每只基金净值历史期数")
    ap.add_argument("--sample", action="store_true", help="小样本：3 页排行、少量档案净值")
    args = ap.parse_args()

    _throttle = max(0.0, args.throttle)
    PACER.configure(_throttle)
    log("全局请求最小间隔 %.2f 秒" % PACER.interval)
    workers = max(1, args.workers)
    OUT_DIR.mkdir(parents=True, exist_ok=True)

    if args.sample:
        args.rank_pages = args.rank_pages or 3
        args.detail_limit = 5
        args.nav_limit = 30

    # 先探测全量页数（仅 rank/all 模式）
    first, _ = get_json("FundMNRank", {"pageIndex": 1, "pageSize": PAGE_SIZE})
    total_count = int(first.get("TotalCount") or 0)
    pages = args.rank_pages or max(1, (total_count + PAGE_SIZE - 1) // PAGE_SIZE)
    log("FundMNRank TotalCount=%d, pages=%d" % (total_count, pages))

    holding_codes = load_holding_codes()
    rank_codes = load_rank_codes()  # 首次运行时为空，rank 阶段结束后重算
    universe = holding_codes or [c for c, _, _ in rank_codes]
    universe_size = len(universe) or (total_count if args.mode in ("all", "rank") else 0)
    detail_cap = args.detail_limit or universe_size
    detail_count = min(detail_cap, universe_size)
    plan = []
    if args.mode in ("all", "rank"):
        plan.append(("rank", pages))
    if args.mode in ("all", "info"):
        plan.append(("info", (universe_size + INFO_BATCH - 1) // INFO_BATCH))
    if args.mode in ("all", "detail"):
        plan.append(("detail", detail_count))
    if args.mode in ("all", "nav"):
        plan.append(("nav", detail_count))
    set_total(max(1, sum(n for _, n in plan)))
    log("plan: %s (total %d)" % (plan, _progress[1]))

    if args.mode in ("all", "rank"):
        fetch_rank(pages, workers)
        rank_codes = load_rank_codes()
        if not holding_codes:
            universe = [c for c, _, _ in rank_codes]
            size = len(universe)
            actual = pages
            if args.mode in ("all", "info"):
                actual += (size + INFO_BATCH - 1) // INFO_BATCH
            count = min(args.detail_limit or size, size)
            if args.mode in ("all", "detail"):
                actual += count
            if args.mode in ("all", "nav"):
                actual += count
            set_total(actual)
    if args.mode in ("all", "info"):
        info_codes = holding_codes or [c for c, _, _ in rank_codes]
        fetch_info(info_codes, workers)
    if args.mode in ("all", "detail", "nav"):
        target = holding_codes or [c for c, _, _ in rank_codes]
        detail_codes = target[:(args.detail_limit or len(target))]
        if args.mode in ("all", "detail"):
            fetch_detail(detail_codes, workers)
        if args.mode in ("all", "nav"):
            fetch_nav(detail_codes, workers, args.nav_limit)

    files = len(list(OUT_DIR.glob("*.json"))) - (1 if (OUT_DIR / "fetch_log.json").exists() else 0)
    fail = len(_failures)
    result = {
        "task": "fund_info", "source": "eastmoney", "fetched_at": datetime.now().astimezone().isoformat(timespec="seconds"),
        "total": _progress[1], "ok": _progress[0] - fail, "fail": fail,
        "failures": _failures[:100], "note": "files=%d" % files,
        "aborted": bool(PACER.blocked), "abort_reason": PACER.blocked,
    }
    (OUT_DIR / "fetch_log.json").write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")
    log("done: tasks=%d ok=%d fail=%d files=%d" % (_progress[1], files, fail, files))
    if fail and _progress[0] == fail:
        return 1
    return 2 if fail else 0


if __name__ == "__main__":
    sys.exit(main())
