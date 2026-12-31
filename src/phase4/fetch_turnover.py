# -*- coding: utf-8 -*-
"""第四阶段：个股历史成交额/成交量补采（只抓原始 JSON，不写库）。

背景：fact_market_cap_daily.amount 只对「有实时快照的最新交易日」有值，
历史交易日由新浪日线回填，无成交额。

数据源：雪球日 K（主，一次请求返回约 400 根含 amount 元 / volume 股）；
东财 push2his kline（备，f56=成交量手、f57=成交额元，该网关容易 IP 级限流）。
只使用成交额/成交量，不使用复权价，因此复权方式不影响口径。

用法：
    python src/phase4/fetch_turnover.py --start-date 2026-01-05 --end-date 2026-11-30
    python src/phase4/fetch_turnover.py --limit 20 --throttle 0.02 --workers 8

输入：STOCK_ANALYSIS_RAW_DIR/security_list.json（fetch_company.py --list-only 生成）
输出：STOCK_ANALYSIS_RAW_DIR/turnover/<company_id>.json（区间内原始 K 线行 + items）
"""
import argparse
import concurrent.futures
import datetime as dt
import gzip
import hashlib
import http.cookiejar
import json
import os
import pathlib
import random
import sys
import threading
import time
import urllib.parse
import urllib.request

ROOT = pathlib.Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "src"))
from collection_http import RequestPacer, UpstreamLimited
PACER = RequestPacer(0.5)
RAW_DIR = pathlib.Path(os.environ.get("STOCK_ANALYSIS_RAW_DIR", ROOT / "data" / "raw"))
LIST_PATH = RAW_DIR / "security_list.json"
OUT_DIR = RAW_DIR / "turnover"

XQ_HOME = "https://xueqiu.com/"
XQ_URL = "https://stock.xueqiu.com/v5/stock/chart/kline.json"
EM_URL = "https://push2his.eastmoney.com/api/qt/stock/kline/get"
UA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/120 Safari/537.36"
_rate_lock = threading.Lock()
_last_call = [0.0]
_throttle = 0.0
_session_lock = threading.Lock()
_opener = [None]
CST = dt.timezone(dt.timedelta(hours=8))
_abort = threading.Event()
_abort_reason = [""]


class AntiCrawlError(RuntimeError):
    """数据源返回反爬页面：重试无意义，应快速失败而不是空转 thousands 家。"""


def log(msg):
    print("[%s] %s" % (dt.datetime.now().strftime("%H:%M:%S"), msg), flush=True)


def xq_symbol(row):
    return ("SH" if row["exchange"] == "SSE" else "SZ") + row["code"]


def em_secid(row):
    """SH -> 1，SZ/BJ -> 0（东财 secid 市场号）。"""
    return ("1." if row["exchange"] == "SSE" else "0.") + row["code"]


def throttle_wait():
    PACER.wait()


def get_opener():
    """雪球需要先访问首页拿 cookie；opener 全局复用，避免每只股票一次会话。"""
    with _session_lock:
        if _opener[0] is None:
            cj = http.cookiejar.CookieJar()
            op = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(cj))
            op.addheaders = [("User-Agent", UA)]
            PACER.wait()
            op.open(XQ_HOME, timeout=20).read(1000)
            _opener[0] = op
        return _opener[0]


def num(value):
    if value is None or value == "-":
        return None
    try:
        return round(float(value), 2)
    except (TypeError, ValueError):
        return None


def sha256(obj):
    text = json.dumps(obj, ensure_ascii=False, sort_keys=True, separators=(",", ":"))
    return hashlib.sha256(text.encode("utf-8")).hexdigest()


def fetch_xueqiu(symbol, start_date, end_date, retries=2):
    end_day = dt.date.fromisoformat(end_date)
    begin = int(dt.datetime.combine(end_day + dt.timedelta(days=1),
                                    dt.time.min, CST).timestamp() * 1000)
    all_rows, column, full = [], None, ""
    while True:
        params = {"symbol": symbol, "begin": str(begin), "period": "day",
                  "type": "before", "count": "-400", "indicator": "kline"}
        full = XQ_URL + "?" + urllib.parse.urlencode(params)
        last = None
        for attempt in range(retries + 1):
            try:
                throttle_wait()
                raw = get_opener().open(full, timeout=25).read()
                if not raw.lstrip().startswith(b"{"):
                    raise AntiCrawlError("雪球返回反爬页面（访问提示）")
                data = json.loads(raw.decode("utf-8", "replace"))
                block = data.get("data") or {}
                page_columns, rows = block.get("column") or [], block.get("item") or []
                if "timestamp" not in page_columns or "amount" not in page_columns:
                    raise RuntimeError("无日 K 或缺少成交额：" + str(data.get("error_description"))[:80])
                if column is not None and page_columns != column:
                    raise RuntimeError("雪球分页字段不一致")
                column = page_columns
                break
            except UpstreamLimited:
                raise
            except AntiCrawlError as ex:
                PACER.stop("雪球返回访问限制，已停止本批次请求，请稍后重试")
            except Exception as ex:
                PACER.handle(ex)
                last = ex
                if attempt < retries:
                    time.sleep(0.5 * (attempt + 1) + random.random() * 0.3)
        else:
            raise RuntimeError("雪球请求失败 %s: %s" % (symbol, last))

        if not rows:
            break
        timestamps = [row[column.index("timestamp")] for row in rows]
        earliest = min(timestamps)
        if earliest >= begin:
            raise RuntimeError("雪球历史分页未向前推进")
        all_rows.extend(rows)
        first_day = dt.datetime.fromtimestamp(earliest / 1000, CST).date().isoformat()
        if first_day <= start_date or len(rows) < 400:
            break
        begin = earliest - 1
    return column or [], all_rows, full, "XUEQIU"


def fetch_eastmoney(row, start_date, end_date, retries=1):
    p = {
        "secid": em_secid(row),
        "fields1": "f1,f2,f3,f4,f5,f6",
        "fields2": "f51,f52,f53,f54,f55,f56,f57,f58,f59,f60,f61",
        "klt": "101", "fqt": "0",
        "beg": start_date.replace("-", ""), "end": end_date.replace("-", ""),
    }
    full = EM_URL + "?" + urllib.parse.urlencode(p)
    last = None
    for attempt in range(retries + 1):
        try:
            throttle_wait()
            req = urllib.request.Request(full, headers={
                "User-Agent": "Mozilla/5.0",
                "Accept": "application/json, text/plain, */*",
                "Accept-Encoding": "gzip",
            })
            with urllib.request.urlopen(req, timeout=25) as resp:
                raw = resp.read()
            if raw[:2] == b"\x1f\x8b":
                raw = gzip.decompress(raw)
            data = json.loads(raw.decode("utf-8", "replace"))
            klines = ((data.get("data") or {}).get("klines")) or []
            if not klines:
                raise RuntimeError("无 K 线数据")
            return klines, full, "EASTMONEY_KLINE"
        except UpstreamLimited:
            raise
        except Exception as ex:
            PACER.handle(ex)
            last = ex
            if attempt < retries:
                time.sleep(0.6 * (attempt + 1) + random.random() * 0.3)
    raise RuntimeError("东财请求失败 %s: %s" % (row["company_id"], last))


def parse_xueqiu(column, rows, start, end):
    """雪球 column = [timestamp, volume(股), open, ..., amount(元), ...]。"""
    idx = {name: i for i, name in enumerate(column)}
    ti, vi, ai = idx.get("timestamp"), idx.get("volume"), idx.get("amount")
    if ti is None or ai is None:
        raise RuntimeError("雪球 column 缺 timestamp/amount")
    kept, items = [], []
    for row in rows:
        if len(row) <= max(ti, ai):
            continue
        try:
            day = dt.datetime.fromtimestamp(row[ti] / 1000, CST).date().isoformat()
        except (TypeError, ValueError, OSError, OverflowError):
            continue
        if not (start <= day <= end):
            continue
        amount = num(row[ai])
        if amount is None:
            continue
        volume = num(row[vi]) if vi is not None and vi < len(row) else None
        kept.append(row)
        items.append({
            "trade_date": day,
            "volume": round(volume / 100, 2) if volume is not None else None,
            "amount": amount,
        })
    return {"column": column, "item": kept}, items


def parse_eastmoney(klines, start, end):
    """日期,开盘,收盘,最高,最低,成交量(手),成交额(元),...。"""
    kept, items = [], []
    for line in klines:
        p = line.split(",")
        if len(p) < 7:
            continue
        if not (start <= p[0] <= end):
            continue
        volume, amount = num(p[5]), num(p[6])
        if amount is None:
            continue
        kept.append(line)
        items.append({"trade_date": p[0], "volume": volume, "amount": amount})
    return {"klines": kept}, items


def main():
    ap = argparse.ArgumentParser(description="个股历史成交额/成交量补采")
    ap.add_argument("--start-date", default="", help="起始交易日 YYYY-MM-DD，默认结束日往前 400 天")
    ap.add_argument("--end-date", default="", help="结束交易日 YYYY-MM-DD，默认今天")
    ap.add_argument("--workers", type=int, default=8)
    ap.add_argument("--throttle", type=float, default=0.02,
                    help="全局请求最小间隔秒数，默认 0.02（50 次/秒）")
    ap.add_argument("--limit", type=int, default=0, help="只处理前 N 家，0=全部")
    ap.add_argument("--skip-existing", action="store_true")
    args = ap.parse_args()

    if not LIST_PATH.exists():
        print("缺少证券清单：%s" % LIST_PATH, file=sys.stderr)
        return 1
    rows = json.loads(LIST_PATH.read_text(encoding="utf-8"))
    if args.limit:
        rows = rows[:args.limit]

    end_date = args.end_date or dt.date.today().isoformat()
    start_date = args.start_date or (dt.date.fromisoformat(end_date) - dt.timedelta(days=400)).isoformat()
    if start_date > end_date:
        ap.error("--start-date 不能晚于 --end-date")

    global _throttle
    _throttle = args.throttle
    PACER.configure(max(0.0, args.throttle))
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    log("交易日范围 %s ~ %s，证券 %d 家，限速 %.3f 秒/请求" %
        (start_date, end_date, len(rows), _throttle))

    ok = fail = skipped = 0
    failures = []
    sources = {}
    state_lock = threading.Lock()
    progress = {"done": 0}
    consecutive = [0]

    def work_item(row):
        nonlocal ok, fail, skipped
        if _abort.is_set():
            return
        path = OUT_DIR / (row["company_id"] + ".json")
        if args.skip_existing and path.exists():
            with state_lock:
                skipped += 1
            return
        try:
            column, krows, url, source = fetch_xueqiu(xq_symbol(row), start_date, end_date)
            raw, items = parse_xueqiu(column, krows, start_date, end_date)
            if not items:
                raise RuntimeError("雪球在所选区间无有效成交额")
        except UpstreamLimited:
            raise
        except Exception as ex:
            print("__TRACE__ %s 雪球行情失败，转东财：%s" %
                  (row["company_id"], str(ex)[:150]), flush=True)
            try:
                klines, url, source = fetch_eastmoney(row, start_date, end_date)
            except Exception as fallback:
                raise RuntimeError("雪球：" + str(ex)[:150] + "；东财：" + str(fallback)[:150]) from fallback
            raw, items = parse_eastmoney(klines, start_date, end_date)
        if not items:
            raise RuntimeError("区间内无有效成交额")
        envelope = {
            "company_id": row["company_id"],
            "code": row["code"],
            "exchange": row["exchange"],
            "name": row.get("name", ""),
            "start_date": start_date,
            "end_date": end_date,
            "fetched_at": dt.datetime.now().astimezone().isoformat(timespec="seconds"),
            "source": source,
            "source_url": url,
            "raw_hash": sha256(raw),
            "raw": raw,
            "items": items,
        }
        tmp = path.with_suffix(".json.tmp")
        tmp.write_text(json.dumps(envelope, ensure_ascii=False), encoding="utf-8")
        tmp.replace(path)
        with state_lock:
            ok += 1
            consecutive[0] = 0
            sources[source] = sources.get(source, 0) + 1

    def work(row):
        nonlocal fail
        if _abort.is_set():
            return
        try:
            work_item(row)
        except Exception as ex:
            with state_lock:
                fail += 1
                consecutive[0] += 1
                if isinstance(ex, UpstreamLimited) and not _abort.is_set():
                    _abort.set()
                    _abort_reason[0] = str(ex)[:200]
                if len(failures) < 200:
                    failures.append({"company_id": row["company_id"], "reason": str(ex)[:200]})
                # 数据源整站风控时连续失败会拖成小时级空转，30 家连续失败即熔断。
                if consecutive[0] >= 30 and not _abort.is_set():
                    _abort.set()
                    _abort_reason[0] = str(failures[0]["reason"])[:200]
        finally:
            with state_lock:
                progress["done"] += 1
                done = progress["done"]
                state = (ok, fail, skipped)
            if done % 100 == 0 or done == len(rows):
                print("__PROGRESS__ %d/%d 成功 %d 失败 %d 跳过 %d"
                      % (done, len(rows), state[0], state[1], state[2]), flush=True)

    started = time.monotonic()
    if rows:
        print("__PROGRESS__ 0/%d 成功 0 失败 0 跳过 0" % len(rows), flush=True)
    with concurrent.futures.ThreadPoolExecutor(max_workers=args.workers) as pool:
        list(pool.map(work, rows))
    log("逐股完成 %d，失败 %d，跳过 %d，来源 %s" % (ok, fail, skipped, sources))
    if rows:
        print("__PROGRESS__ %d/%d 成功 %d 失败 %d 跳过 %d"
              % (progress["done"], len(rows), ok, fail, skipped), flush=True)

    fetched = dt.datetime.now().astimezone().isoformat(timespec="seconds")
    manifest = {
        "task": "market_turnover",
        "source": "XUEQIU+EASTMONEY_KLINE",
        "start_date": start_date, "end_date": end_date,
        "fetched_at": fetched,
        "total": len(rows), "ok": ok, "fail": fail, "skip": skipped,
        "sources": sources,
        "aborted": _abort.is_set(), "abort_reason": _abort_reason[0],
        "elapsed_seconds": round(time.monotonic() - started, 1),
    }
    (OUT_DIR / "manifest.json").write_text(
        json.dumps(manifest, ensure_ascii=False, indent=2), encoding="utf-8")
    (OUT_DIR / "fetch_log.json").write_text(
        json.dumps({"fetched_at": fetched, "total": len(rows),
                    "ok": ok, "fail": fail, "failures": failures,
                    "aborted": _abort.is_set(), "abort_reason": _abort_reason[0]},
                   ensure_ascii=False, indent=2), encoding="utf-8")
    log("完成：%s" % json.dumps(manifest, ensure_ascii=False))
    if _abort.is_set():
        log("数据源不可用，已熔断：%s" % _abort_reason[0])
        return 2 if ok > 0 else 1
    return 0 if fail == 0 else 2


if __name__ == "__main__":
    sys.exit(main())
