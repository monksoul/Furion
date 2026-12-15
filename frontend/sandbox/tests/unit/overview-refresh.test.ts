import { act, renderHook } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

const refreshAllSurfaces = vi.hoisted(() => vi.fn<() => Promise<void>>(() => Promise.resolve()));

vi.mock('@/lib/api/refresh-all', () => ({ refreshAllSurfaces }));

import { useFullRefresh } from '@/components/shell/use-full-refresh';

describe('总览页全量刷新', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    refreshAllSurfaces.mockClear();
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('只在手动刷新时触发全量刷新', () => {
    const { result } = renderHook(() => useFullRefresh());

    vi.advanceTimersByTime(60_000);
    expect(refreshAllSurfaces).toHaveBeenCalledTimes(0);

    act(() => result.current.refreshAll());
    expect(refreshAllSurfaces).toHaveBeenCalledTimes(1);
  });
});
