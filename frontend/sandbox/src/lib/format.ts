const DATE_TIME_OPTIONS: Intl.DateTimeFormatOptions = {
  year: 'numeric',
  month: '2-digit',
  day: '2-digit',
  hour: '2-digit',
  minute: '2-digit',
  second: '2-digit',
};

const dateTimeFormatters = new Map<string, Intl.DateTimeFormat>();
const calendarDateFormatters = new Map<string, Intl.DateTimeFormat>();
const clockTimeFormatters = new Map<string, Intl.DateTimeFormat>();
const integerFormatters = new Map<string, Intl.NumberFormat>();
const decimal1Formatters = new Map<string, Intl.NumberFormat>();
const decimal2Formatters = new Map<string, Intl.NumberFormat>();

function cached<T>(store: Map<string, T>, locale: string, create: () => T): T {
  const existing = store.get(locale);
  if (existing !== undefined) return existing;
  const created = create();
  store.set(locale, created);
  return created;
}

function dateTimeFormatter(locale: string): Intl.DateTimeFormat {
  return cached(dateTimeFormatters, locale, () => new Intl.DateTimeFormat(locale, DATE_TIME_OPTIONS));
}

/** 按语言格式化日历日期 */
export function formatCalendarDate(value: Date, locale: string): string {
  return cached(
    calendarDateFormatters,
    locale,
    () => new Intl.DateTimeFormat(locale, { year: 'numeric', month: 'long', day: 'numeric', weekday: 'long' }),
  ).format(value);
}

/** 按语言格式化时钟时间 */
export function formatClockTime(value: Date, locale: string): string {
  return cached(
    clockTimeFormatters,
    locale,
    () => new Intl.DateTimeFormat(locale, { hour: '2-digit', minute: '2-digit', hourCycle: 'h23' }),
  ).format(value);
}

function integerFormatter(locale: string): Intl.NumberFormat {
  return cached(integerFormatters, locale, () => new Intl.NumberFormat(locale));
}

function decimalFormatter(locale: string, digits: 1 | 2): Intl.NumberFormat {
  return cached(
    digits === 1 ? decimal1Formatters : decimal2Formatters,
    locale,
    () => new Intl.NumberFormat(locale, { maximumFractionDigits: digits }),
  );
}

/** 按语言格式化 ISO 时间 */
export function formatDateTime(value: string | null | undefined, locale: string): string {
  if (!value) return '—';
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return '—';
  return dateTimeFormatter(locale).format(date);
}

/** 格式化毫秒时长 */
export function formatDuration(milliseconds: number, locale: string): string {
  if (!Number.isFinite(milliseconds) || milliseconds < 0) return '—';
  if (milliseconds < 1000) {
    return decimalFormatter(locale, 1).format(milliseconds) + ' ms';
  }
  return decimalFormatter(locale, 2).format(milliseconds / 1000) + ' s';
}

/** 按语言格式化整数 */
export function formatNumber(value: number, locale: string): string {
  if (!Number.isFinite(value)) return '—';
  return integerFormatter(locale).format(value);
}

/** 只接受绝对 HTTP(S) 地址 */
export function safeExternalUrl(value: string | null | undefined): string | null {
  if (!value) return null;
  try {
    const url = new URL(value);
    return url.protocol === 'http:' || url.protocol === 'https:' ? url.toString() : null;
  } catch {
    return null;
  }
}

/** 只接受站内根路径，拒绝协议相对与反斜杠形式 */
export function safeSitePath(value: string | null | undefined): string | null {
  if (!value) return null;
  const trimmed = value.trim();
  if (!trimmed.startsWith('/') || trimmed.startsWith('//')) return null;
  if (/[\\\s]/.test(trimmed)) return null;
  for (let index = 0; index < trimmed.length; index += 1) {
    const code = trimmed.charCodeAt(index);
    if (code < 0x20 || code === 0x7f) return null;
  }
  return trimmed;
}

/** 首字母转大写 */
export function capitalize(value: string): string {
  return value.length === 0 ? value : value.charAt(0).toUpperCase() + value.slice(1);
}

/** 格式化事件 JSON 负载 */
export function tryPrettyJson(value: string | null | undefined): string | null {
  if (!value) return null;
  try {
    return JSON.stringify(JSON.parse(value), null, 2);
  } catch {
    return value;
  }
}

/** 去掉构建元数据 */
export function formatVersion(value: string | null | undefined): string {
  if (value === null || value === undefined || value.length === 0) return '—';
  const plus = value.indexOf('+');
  return plus > 0 ? value.slice(0, plus) : value;
}
