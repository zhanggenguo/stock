import { homePath, isEnabled, type PagePath } from '../routes/menu';

export const storageKey = 'stock-analysis.layout.v1';
export interface LayoutState {
  version: 1;
  opened: PagePath[];
  lastPath: PagePath;
  collapsed: boolean;
}

export function parseLayout(raw: string | null): LayoutState {
  const fallback: LayoutState = { version: 1, opened: [homePath], lastPath: homePath, collapsed: false };
  try {
    const data: unknown = raw ? JSON.parse(raw) : null;
    if (!data || typeof data !== 'object') return fallback;
    const value = data as Record<string, unknown>;
    if (value.version !== 1) return fallback;
    const paths = Array.isArray(value.opened)
      ? value.opened.filter((p): p is PagePath => typeof p === 'string' && isEnabled(p)) : [];
    const opened = [...new Set([homePath, ...paths])];
    return { version: 1, opened, lastPath: typeof value.lastPath === 'string' && opened.includes(value.lastPath as PagePath)
      ? value.lastPath as PagePath : homePath, collapsed: value.collapsed === true };
  } catch { return fallback; }
}

export function readLayout(): LayoutState {
  try { return parseLayout(localStorage.getItem(storageKey)); }
  catch { return parseLayout(null); }
}
export function saveLayout(state: LayoutState): void {
  try { localStorage.setItem(storageKey, JSON.stringify(state)); }
  catch { /* 浏览器禁用存储时仍允许页面操作。 */ }
}

export function closePage(opened: PagePath[], path: PagePath, active: PagePath) {
  if (path === homePath || !opened.includes(path)) return { opened, active };
  const index = opened.indexOf(path);
  const remaining = opened.filter(p => p !== path);
  return { opened: remaining, active: active === path ? remaining[Math.min(index, remaining.length - 1)] ?? homePath : active };
}
