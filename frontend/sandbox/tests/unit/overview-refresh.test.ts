import { renderHook } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

const refreshAllSurfaces = vi.hoisted(() => vi.fn<() => Promise<void>>(() => Promise.resolve()));

vi.mock('@/lib/api/refresh-all', () => ({ refreshAllSurfaces }));

import { useScheduledFullRefresh } from '@/components/shell/use-full-refresh';

describe('总览页进入后的全量刷新时点', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    refreshAllSurfaces.mockClear();
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('按 1s / 3s / 10s / 18s / 25s 各触发一次，离开页面后停止', () => {
    const { unmount } = renderHook(() => useScheduledFullRefresh());

    vi.advanceTimersByTime(999);
    expect(refreshAllSurfaces).toHaveBeenCalledTimes(0);
    vi.advanceTimersByTime(1);
    expect(refreshAllSurfaces).toHaveBeenCalledTimes(1);
    vi.advanceTimersByTime(2001);
    expect(refreshAllSurfaces).toHaveBeenCalledTimes(2);
    vi.advanceTimersByTime(7000);
    expect(refreshAllSurfaces).toHaveBeenCalledTimes(3);
    vi.advanceTimersByTime(8000);
    expect(refreshAllSurfaces).toHaveBeenCalledTimes(4);
    vi.advanceTimersByTime(7000);
    expect(refreshAllSurfaces).toHaveBeenCalledTimes(5);

    unmount();
    vi.advanceTimersByTime(60_000);
    expect(refreshAllSurfaces).toHaveBeenCalledTimes(5);
  });
});
