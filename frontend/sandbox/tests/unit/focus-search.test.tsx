import { render, screen } from '@testing-library/react';
import { act } from 'react';
import { useRef } from 'react';
import { afterEach, describe, expect, it } from 'vitest';
import { FOCUS_SEARCH_EVENT, hasFocusSearchTarget, useFocusSearch } from '@/hooks/use-focus-search';

function SearchProbe() {
  useFocusSearch();
  return (
    <main>
      <input aria-label="page-search" />
      <button type="button">elsewhere</button>
    </main>
  );
}

function RefProbe() {
  const ref = useRef<HTMLInputElement>(null);
  useFocusSearch(ref);
  return (
    <main>
      <button type="button">first</button>
      <input ref={ref} aria-label="ref-search" />
    </main>
  );
}

function pressSearchShortcut(): void {
  act(() => {
    window.dispatchEvent(new Event(FOCUS_SEARCH_EVENT));
  });
}

describe('useFocusSearch', () => {
  afterEach(() => {
    document.body.innerHTML = '';
  });

  it('没有页面注册搜索目标时报告 false，供快捷键回退到命令面板', () => {
    expect(hasFocusSearchTarget()).toBe(false);
  });

  it('挂载后注册目标，/ 事件聚焦主内容区的输入框', () => {
    render(<SearchProbe />);
    expect(hasFocusSearchTarget()).toBe(true);

    pressSearchShortcut();

    expect(document.activeElement).toBe(screen.getByLabelText('page-search'));
  });

  it('传入 ref 时优先聚焦该控件而不是第一个输入框', () => {
    render(<RefProbe />);

    pressSearchShortcut();

    expect(document.activeElement).toBe(screen.getByLabelText('ref-search'));
  });

  it('卸载后取消注册', () => {
    const view = render(<SearchProbe />);
    expect(hasFocusSearchTarget()).toBe(true);

    view.unmount();

    expect(hasFocusSearchTarget()).toBe(false);
  });
});
