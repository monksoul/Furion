const DATE_TIME_OPTIONS: Intl.DateTimeFormatOptions = {
  year: 'numeric',
  month: '2-digit',
  day: '2-digit',
  hour: '2-digit',
  minute: '2-digit',
  second: '2-digit'
};

const dateTimeFormatters = new Map<string, Intl.DateTimeFormat>();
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

function integerFormatter(locale: string): Intl.NumberFormat {
  return cached(integerFormatters, locale, () => new Intl.NumberFormat(locale));
}

function decimalFormatter(locale: string, digits: 1 | 2): Intl.NumberFormat {
  return cached(digits === 1 ? decimal1Formatters : decimal2Formatters, locale, () =>
    new Intl.NumberFormat(locale, { maximumFractionDigits: digits }));
}

/**
 * 按语言格式化 ISO 时间
 *
 * @param value ISO 时间字符串，空值或非法值显示破折号
 * @param locale 当前语言
 * @returns 用户本地时区的日期时间
 */
export function formatDateTime(value: string | null | undefined, locale: string): string {
  if (!value) return '—';
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return '—';
  return dateTimeFormatter(locale).format(date);
}

/**
 * 格式化毫秒时长
 *
 * @param milliseconds 毫秒数，小于 1 秒按毫秒显示
 * @param locale 当前语言
 * @returns 带单位的时长，非法值显示破折号
 */
export function formatDuration(milliseconds: number, locale: string): string {
  if (!Number.isFinite(milliseconds) || milliseconds < 0) return '—';
  if (milliseconds < 1000) {
    return decimalFormatter(locale, 1).format(milliseconds) + ' ms';
  }
  return decimalFormatter(locale, 2).format(milliseconds / 1000) + ' s';
}

/**
 * 按语言格式化整数
 *
 * @param value 数值
 * @param locale 当前语言
 * @returns 带分组分隔符的整数，非法值显示破折号
 */
export function formatNumber(value: number, locale: string): string {
  if (!Number.isFinite(value)) return '—';
  return integerFormatter(locale).format(value);
}

/**
 * 只接受外部数据里的绝对 HTTP 地址
 *
 * @param value 待校验地址
 * @returns 规范化后的地址，非 HTTP(S) 或非法时为 null
 */
export function safeExternalUrl(value: string | null | undefined): string | null {
  if (!value) return null;
  try {
    const url = new URL(value);
    return url.protocol === 'http:' || url.protocol === 'https:' ? url.toString() : null;
  } catch {
    return null;
  }
}

/**
 * 首字母转大写，用于由枚举值拼装翻译键
 *
 * @param value 原字符串
 * @returns 首字母大写后的字符串，空串原样返回
 */
export function capitalize(value: string): string {
  return value.length === 0 ? value : value.charAt(0).toUpperCase() + value.slice(1);
}

/**
 * 格式化事件 JSON 负载，解析失败时原样展示
 *
 * @param value JSON 字符串
 * @returns 缩进后的 JSON，空值返回 null
 */
export function tryPrettyJson(value: string | null | undefined): string | null {
  if (!value) return null;
  try {
    return JSON.stringify(JSON.parse(value), null, 2);
  } catch {
    return value;
  }
}

/**
 * 去掉构建元数据，只保留语义版本
 *
 * @param value 版本字符串，可带 +build 后缀
 * @returns 语义版本，空值显示破折号
 */
export function formatVersion(value: string | null | undefined): string {
  if (value === null || value === undefined || value.length === 0) return '—';
  const plus = value.indexOf('+');
  return plus > 0 ? value.slice(0, plus) : value;
}
