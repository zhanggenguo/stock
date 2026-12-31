# -*- coding: utf-8 -*-
"""按日期直接获取沪深交易所 A 股成交额（不请求个股）。"""
import argparse
import datetime as dt
import json
import os
from pathlib import Path
import sys
import time
from decimal import Decimal
from urllib.parse import urlencode
from urllib.request import Request, urlopen

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'src'))
from collection_http import RequestPacer, UpstreamLimited
PACER = RequestPacer(0.5)
OUT = Path(os.environ.get('STOCK_ANALYSIS_RAW_DIR', ROOT / 'data' / 'raw')) / 'turnover'
UA = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/120 Safari/537.36'

def request(url, params, referer):
    req = Request(url + '?' + urlencode(params), headers={'User-Agent': UA, 'Referer': referer})
    for attempt in range(3):
        try:
            PACER.wait()
            with urlopen(req, timeout=20) as response:
                return json.load(response)
        except UpstreamLimited:
            raise
        except (OSError, ValueError) as ex:
            PACER.handle(ex)
            if attempt == 2:
                raise
            time.sleep(1 + attempt)

def fetch_day(day):
    date = day.isoformat()
    sh = request('https://query.sse.com.cn/commonQuery.do', {
        'sqlId': 'COMMON_SSE_SJ_GPSJ_CJGK_MRGK_C', 'PRODUCT_CODE': '01,02,03,11,17',
        'type': 'inParams', 'SEARCH_DATE': date}, 'https://www.sse.com.cn/')
    rows = sh.get('result')
    if not isinstance(rows, list):
        raise ValueError('上交所返回格式异常')
    a = {r.get('PRODUCT_CODE'): r for r in rows}
    if not rows:
        return None
    if any(c not in a or a[c].get('TRADE_DATE') != day.strftime('%Y%m%d') for c in ('01', '03')):
        raise ValueError('上交所数据不完整或日期不匹配')
    sh_amount = sum(Decimal(a[c]['TRADE_AMT'].replace(',', '')) for c in ('01', '03'))
    sz = request('https://www.szse.cn/api/report/ShowReport/data', {
        'SHOWTYPE': 'JSON', 'CATALOGID': '1803_sczm', 'TABKEY': 'tab1',
        'txtQueryDate': date}, 'https://www.szse.cn/')
    tab = next((x for x in sz if x.get('metadata', {}).get('tabkey') == 'tab1'), None)
    if not tab or tab.get('metadata', {}).get('subname') != date:
        raise ValueError('深交所数据日期不匹配')
    data = {r.get('lbmc', '').replace('&nbsp;', '').strip(): r for r in tab.get('data', [])}
    if not all(c in data for c in ('主板A股', '创业板A股')):
        raise ValueError('深交所 A 股数据不完整')
    if '亿元' not in tab['metadata']['cols']['cjje']:
        raise ValueError('深交所成交额单位发生变化')
    sz_amount = sum(Decimal(data[c]['cjje'].replace(',', '')) for c in ('主板A股', '创业板A股'))
    if sh_amount <= 0 or sz_amount <= 0:
        raise ValueError('交易所成交额无效')
    return {'trade_date': date, 'SSE': str(sh_amount * 100000000),
            'SZSE': str(sz_amount * 100000000)}

def main():
    p = argparse.ArgumentParser()
    p.add_argument('--start-date', required=True)
    p.add_argument('--end-date', required=True)
    p.add_argument('--throttle', type=float, default=0.05)
    a = p.parse_args()
    if a.throttle < 0:
        p.error('请求间隔不能小于 0')
    PACER.configure(a.throttle)
    start, end = dt.date.fromisoformat(a.start_date), dt.date.fromisoformat(a.end_date)
    if start > end:
        p.error('开始日期不能晚于结束日期')
    days = [start + dt.timedelta(days=i) for i in range((end-start).days+1)
            if (start + dt.timedelta(days=i)).weekday() < 5]
    OUT.mkdir(parents=True, exist_ok=True)
    items, errors, stopped = [], [], False
    for i, day in enumerate(days, 1):
        try:
            item = fetch_day(day)
            if item:
                items.append(item)
                print(f'{day}: 交易所汇总获取成功', flush=True)
            else:
                print(f'{day}: 上交所无数据，跳过', flush=True)
        except UpstreamLimited as ex:
            errors.append(f'{day}: {ex}')
            stopped = True
            print(f'{day}: 采集停止 {ex}', flush=True)
            print(f'__PROGRESS__ {i}/{len(days)}', flush=True)
            break
        except Exception as ex:
            errors.append(f'{day}: {ex}')
            print(f'{day}: 获取失败 {ex}', flush=True)
        print(f'__PROGRESS__ {i}/{len(days)}', flush=True)
        if a.throttle > 0:
            time.sleep(a.throttle)
    (OUT / 'market_totals.json').write_text(json.dumps({'items': items}, ensure_ascii=False), encoding='utf-8')
    log = {'total': len(days), 'ok': len(items), 'fail': len(errors), 'failures': errors,
           'aborted': stopped, 'abort_reason': PACER.blocked}
    if errors:
        log['abort_reason'] = '; '.join(errors[:3])
    (OUT / 'fetch_log.json').write_text(json.dumps(log, ensure_ascii=False), encoding='utf-8')
    return 0 if not errors else (2 if items else 1)

if __name__ == '__main__':
    sys.exit(main())
