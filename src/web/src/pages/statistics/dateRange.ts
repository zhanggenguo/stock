import type { DateRange } from './types';

export function chinaToday(now = new Date()): string {
  const parts = new Intl.DateTimeFormat('en-CA', {
    timeZone: 'Asia/Shanghai', year: 'numeric', month: '2-digit', day: '2-digit',
  }).formatToParts(now);
  const get = (type: string) => parts.find(p => p.type === type)!.value;
  return get('year') + '-' + get('month') + '-' + get('day');
}
const dateText = (d: Date) => d.toISOString().slice(0, 10);
const utcDate = (text: string) => new Date(text + 'T00:00:00Z');
export function presetRange(preset: string, today = chinaToday()): DateRange {
  const date = utcDate(today);
  if (preset.endsWith('y')) {
    const years = Number(preset.slice(0, -1));
    const month = date.getUTCMonth();
    const day = date.getUTCDate();
    date.setUTCDate(1);
    date.setUTCFullYear(date.getUTCFullYear() - years);
    const last = new Date(Date.UTC(date.getUTCFullYear(), month + 1, 0)).getUTCDate();
    date.setUTCDate(Math.min(day, last));
  } else {
    date.setUTCDate(date.getUTCDate() - Number(preset) + 1);
  }
  return { from: dateText(date), to: today };
}
export function customRange(startYear: number, startMonth: number, endYear: number, endMonth: number,
  today = chinaToday()): DateRange | null {
  if (![startYear, startMonth, endYear, endMonth].every(Number.isInteger)
    || startYear < 1900 || endYear < 1900 || startMonth < 1 || startMonth > 12 || endMonth < 1 || endMonth > 12)
    return null;
  const from = dateText(new Date(Date.UTC(startYear, startMonth - 1, 1)));
  const end = dateText(new Date(Date.UTC(endYear, endMonth, 0)));
  const endMonthStart = dateText(new Date(Date.UTC(endYear, endMonth - 1, 1)));
  if (from > end || endMonthStart > today) return null;
  return { from, to: end > today ? today : end };
}
