import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { useResetPageOnFilterChange, useUrlDraft } from '@/lib/query';

/** 只挂筛选与页码 hook 的测试壳，不渲染任何界面。 */
function PageResetHarness({ level }: { level: string | null }) {
  useResetPageOnFilterChange([level]);
  return null;
}

/** 把地址草稿渲染成可输入的框，便于验证外部改动会回写草稿。 */
function DraftHarness({ params }: { params: URLSearchParams }) {
  const [value, setValue] = useUrlDraft('q', params);
  return <input aria-label="搜索" value={value} onChange={(event) => setValue(event.target.value)} />;
}

/** 把浏览器地址复位到指定查询串。 */
function setLocation(search: string): void {
  window.history.replaceState(null, '', '/furion/zh-CN/observe/' + search);
}

describe('地址与筛选状态同步', () => {
  afterEach(() => {
    setLocation('');
    vi.restoreAllMocks();
  });

  it('首次渲染不动页码，深链刷新仍停在原页', () => {
    setLocation('?page=3&level=error');
    const { rerender } = render(<PageResetHarness level="error" />);

    expect(window.location.search).toContain('page=3');

    // 同一份筛选再次渲染（例如后台刷新引起）同样不能清掉页码。
    rerender(<PageResetHarness level="error" />);
    expect(window.location.search).toContain('page=3');
  });

  it('筛选真的变化后退回第一页，其余查询参数保留', () => {
    setLocation('?page=3&level=error');
    const { rerender } = render(<PageResetHarness level="error" />);

    rerender(<PageResetHarness level="warning" />);

    expect(window.location.search).not.toContain('page=');
    expect(window.location.search).toContain('level=error');
  });

  it('本来就没有页码时不做无意义的地址写入', () => {
    setLocation('?level=error');
    const replace = vi.spyOn(window.history, 'replaceState');
    const { rerender } = render(<PageResetHarness level="error" />);
    rerender(<PageResetHarness level="warning" />);

    expect(replace).not.toHaveBeenCalled();
  });

  it('输入草稿跟随外部地址变化重置', async () => {
    const first = new URLSearchParams('q=abc');
    const { rerender } = render(<DraftHarness params={first} />);
    const input = screen.getByLabelText('搜索');
    expect(input).toHaveValue('abc');

    await userEvent.type(input, 'd');
    expect(input).toHaveValue('abcd');

    // 浏览器前进后退把地址改成另一个值：草稿必须跟着变，不能停在旧输入。
    rerender(<DraftHarness params={new URLSearchParams('q=zzz')} />);
    expect(input).toHaveValue('zzz');
  });

  it('地址里的值没变时保留正在输入的内容', async () => {
    const params = new URLSearchParams('q=abc');
    const { rerender } = render(<DraftHarness params={params} />);
    const input = screen.getByLabelText('搜索');

    await userEvent.type(input, 'x');
    rerender(<DraftHarness params={new URLSearchParams('q=abc')} />);
    expect(input).toHaveValue('abcx');
  });

  it('空地址时草稿为空字符串而不是 undefined', () => {
    render(<DraftHarness params={new URLSearchParams('')} />);
    expect(screen.getByLabelText('搜索')).toHaveValue('');
  });
});
