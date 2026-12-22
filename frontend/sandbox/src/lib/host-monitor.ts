const BYTE_UNITS = ['B', 'KB', 'MB', 'GB', 'TB', 'PB'] as const;

const numberFormatters = new Map<string, Intl.NumberFormat>();
const clockFormatters = new Map<string, Intl.DateTimeFormat>();

function cachedFormatter(
  store: Map<string, Intl.NumberFormat>,
  key: string,
  create: () => Intl.NumberFormat,
): Intl.NumberFormat {
  const existing = store.get(key);
  if (existing !== undefined) return existing;
  const created = create();
  store.set(key, created);
  return created;
}

/** 格式化字节数 */
export function formatBytes(value: number | null | undefined, locale: string): string {
  if (value === null || value === undefined || !Number.isFinite(value) || value < 0) return '—';
  let scaled = value;
  let index = 0;
  while (scaled >= 1024 && index < BYTE_UNITS.length - 1) {
    scaled /= 1024;
    index += 1;
  }
  const digits = index === 0 || scaled >= 100 ? 0 : scaled >= 10 ? 1 : 2;
  const formatter = cachedFormatter(
    numberFormatters,
    locale + ':bytes:' + String(digits),
    () => new Intl.NumberFormat(locale, { maximumFractionDigits: digits, minimumFractionDigits: 0 }),
  );
  return formatter.format(scaled) + ' ' + BYTE_UNITS[index];
}

/** 格式化每秒字节数 */
export function formatBytesRate(value: number | null | undefined, locale: string): string {
  if (value === null || value === undefined || !Number.isFinite(value) || value < 0) return '—';
  return formatBytes(value, locale) + '/s';
}

/** 格式化百分比 */
export function formatPercent(value: number | null | undefined, locale: string): string {
  if (value === null || value === undefined || !Number.isFinite(value)) return '—';
  const formatter = cachedFormatter(
    numberFormatters,
    locale + ':percent',
    () => new Intl.NumberFormat(locale, { maximumFractionDigits: 1, minimumFractionDigits: 0 }),
  );
  return formatter.format(value) + '%';
}

/** 格式化秒数时长的两个最大单位 */
export function formatUptime(seconds: number | null | undefined, locale: string): string {
  if (seconds === null || seconds === undefined || !Number.isFinite(seconds) || seconds < 0) return '—';
  const total = Math.floor(seconds);
  const days = Math.floor(total / 86400);
  const hours = Math.floor((total % 86400) / 3600);
  const minutes = Math.floor((total % 3600) / 60);
  const remainder = total % 60;
  const unit = (value: number, name: 'day' | 'hour' | 'minute' | 'second'): string =>
    new Intl.NumberFormat(locale, {
      style: 'unit',
      unit: name,
      unitDisplay: 'narrow',
      maximumFractionDigits: 0,
    }).format(value);
  if (days > 0) return unit(days, 'day') + ' ' + unit(hours, 'hour');
  if (hours > 0) return unit(hours, 'hour') + ' ' + unit(minutes, 'minute');
  if (minutes > 0) return unit(minutes, 'minute') + ' ' + unit(remainder, 'second');
  return unit(remainder, 'second');
}

/** 格式化趋势图时间轴标签 */
export function formatTrendTime(value: string, locale: string): string {
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return '';
  const key = locale + ':clock';
  let formatter = clockFormatters.get(key);
  if (formatter === undefined) {
    formatter = new Intl.DateTimeFormat(locale, {
      hour: '2-digit',
      minute: '2-digit',
      second: '2-digit',
      hourCycle: 'h23',
    });
    clockFormatters.set(key, formatter);
  }
  return formatter.format(date);
}

/** 格式化持续秒数为完整时钟文本 */
export function formatUptimeLong(seconds: number, locale: string): string {
  if (!Number.isFinite(seconds) || seconds < 0) return '—';
  let remaining = Math.floor(seconds);
  const days = Math.floor(remaining / 86400);
  remaining %= 86400;
  const hours = Math.floor(remaining / 3600);
  remaining %= 3600;
  const minutes = Math.floor(remaining / 60);
  const rest = remaining % 60;
  const pad = (value: number): string => String(value).padStart(2, '0');
  const clock = pad(hours) + ':' + pad(minutes) + ':' + pad(rest);
  if (days === 0) return clock;
  const dayText = new Intl.NumberFormat(locale, { style: 'unit', unit: 'day', unitDisplay: 'narrow' }).format(days);
  return dayText + ' ' + clock;
}
