import { act, screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { LiveClock } from '@/components/common/LiveClock';
import { formatCalendarDate, formatClockTime } from '@/lib/format';
import { renderWithIntl } from '../support/render';

vi.mock('@/lib/media', () => ({ useDesktop: () => true }));

const START = new Date('2026-11-30T07:43:12Z');
const NEXT = new Date('2026-11-30T07:44:12Z');

describe('实时时钟', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(START);
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('显示本地日期和时钟，并在时间变化后刷新', () => {
    renderWithIntl(<LiveClock locale="zh-CN" />);

    expect(screen.getByText(formatCalendarDate(START, 'zh-CN'))).toBeInTheDocument();
    expect(screen.getByText(formatClockTime(START, 'zh-CN'))).toBeInTheDocument();

    act(() => {
      vi.setSystemTime(NEXT);
      vi.advanceTimersByTime(1000);
    });

    expect(screen.getByText(formatClockTime(NEXT, 'zh-CN'))).toBeInTheDocument();
  });

  it('英文使用本地化日期和 24 小时时间', () => {
    renderWithIntl(<LiveClock locale="en" />, 'en');

    expect(screen.getByText(formatCalendarDate(START, 'en'))).toBeInTheDocument();
    expect(screen.getByText(/^\d{2}:\d{2}$/)).toBeInTheDocument();
  });
});
