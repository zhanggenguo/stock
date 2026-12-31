"""采集进程共享的保守请求间隔与上游限流处理。"""
import email.utils
import threading
import time
import urllib.error


class UpstreamLimited(RuntimeError):
    """上游明确拒绝或限流；本批次不再继续请求。"""


class RequestPacer:
    def __init__(self, minimum_seconds):
        self.interval = minimum_seconds
        self._lock = threading.Lock()
        self._last = None
        self._until = 0.0
        self._blocked = None

    def configure(self, requested):
        self.interval = max(self.interval, requested)

    @property
    def blocked(self):
        with self._lock:
            return self._blocked

    def stop(self, reason):
        with self._lock:
            self._blocked = reason
        raise UpstreamLimited(reason)

    def wait(self):
        while True:
            with self._lock:
                if self._blocked:
                    raise UpstreamLimited(self._blocked)
                now = time.monotonic()
                next_time = max(self._until, (self._last + self.interval) if self._last is not None else now)
                if next_time <= now:
                    self._last = now
                    return
                wait = next_time - now
            time.sleep(wait)

    def handle(self, error):
        if not isinstance(error, urllib.error.HTTPError):
            return
        if error.code in (403, 429):
            reason = f"数据源返回 HTTP {error.code}，已停止本批次请求，请稍后重试"
            retry_after = error.headers.get('Retry-After') if error.headers else None
            if retry_after:
                reason += f"（Retry-After: {retry_after}）"
            self.stop(reason)
        if error.code == 503 and error.headers:
            header = error.headers.get('Retry-After')
            if not header:
                return
            try:
                seconds = float(header)
            except ValueError:
                try:
                    seconds = email.utils.parsedate_to_datetime(header).timestamp() - time.time()
                except (TypeError, ValueError, OverflowError):
                    return
            if seconds > 60:
                reason = f"数据源要求等待 {header}，已停止本批次请求，请稍后重试"
                self.stop(reason)
            with self._lock:
                self._until = max(self._until, time.monotonic() + max(0, seconds))
