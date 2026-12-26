import { describe, expect, it } from 'vitest';
import { GarbageCollectionResultSchema, HostMonitorSchema } from '@/lib/api/schemas';
import { formatBytes, formatPercent, formatTrendTime, formatUptime, formatUptimeLong } from '@/lib/host-monitor';
import { HOST_MONITOR } from '../support/host-monitor';

describe('宿主资源数据与格式化', () => {
  it('格式化字节与百分比', () => {
    expect(formatBytes(0, 'zh-CN')).toBe('0 B');
    expect(formatBytes(1024, 'zh-CN')).toBe('1 KB');
    expect(formatBytes(1536, 'zh-CN')).toBe('1.5 KB');
    expect(formatBytes(1024 * 1024 * 1024, 'zh-CN')).toBe('1 GB');
    expect(formatBytes(16 * 1024 * 1024 * 1024, 'en')).toBe('16 GB');
    expect(formatBytes(null, 'zh-CN')).toBe('—');
    expect(formatBytes(-1, 'zh-CN')).toBe('—');
    expect(formatPercent(12.5, 'zh-CN')).toBe('12.5%');
    expect(formatPercent(50, 'en')).toBe('50%');
    expect(formatPercent(null, 'zh-CN')).toBe('—');
  });

  it('格式化运行时长与趋势时间', () => {
    expect(formatUptime(59, 'en')).toContain('59');
    expect(formatUptime(90061, 'en')).toContain('1');
    expect(formatUptime(-1, 'en')).toBe('—');
    expect(formatUptime(null, 'en')).toBe('—');
    expect(formatUptimeLong(90061, 'en').endsWith('01:01:01')).toBe(true);
    expect(formatUptimeLong(NaN, 'en')).toBe('—');
    expect(formatTrendTime('2026-01-02T03:04:05Z', 'zh-CN')).toMatch(/^\d{2}:\d{2}:\d{2}$/);
    expect(formatTrendTime('not-a-date', 'zh-CN')).toBe('');
  });

  it('校验宿主资源响应与进程数字段', () => {
    expect(HostMonitorSchema.safeParse(HOST_MONITOR).success).toBe(true);
    expect(
      HostMonitorSchema.safeParse({ ...HOST_MONITOR, hardware: { ...HOST_MONITOR.hardware, processCount: null } })
        .success,
    ).toBe(true);
    expect(
      HostMonitorSchema.safeParse({ ...HOST_MONITOR, hardware: { ...HOST_MONITOR.hardware, processCount: 'many' } })
        .success,
    ).toBe(false);
    expect(HostMonitorSchema.safeParse({ ...HOST_MONITOR, systemInfo: {} }).success).toBe(false);
  });

  it('校验宿主垃圾回收响应', () => {
    expect(
      GarbageCollectionResultSchema.safeParse({
        beforeBytes: 2048,
        afterBytes: 1024,
        freedBytes: 1024,
        durationMilliseconds: 12.5,
      }).success,
    ).toBe(true);
    expect(
      GarbageCollectionResultSchema.safeParse({ beforeBytes: 2048, afterBytes: 1024, freedBytes: 1024 }).success,
    ).toBe(false);
    expect(
      GarbageCollectionResultSchema.safeParse({
        beforeBytes: '2048',
        afterBytes: 1024,
        freedBytes: 1024,
        durationMilliseconds: 12.5,
      }).success,
    ).toBe(false);
  });
});
