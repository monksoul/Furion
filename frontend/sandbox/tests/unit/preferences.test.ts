import { beforeEach, describe, expect, it } from 'vitest';
import { persistLocale, usePreferences } from '@/stores/preferences';
import { PREFERENCE_KEYS } from '@/lib/constants';

describe('默认偏好', () => {
  it('默认收起左侧导航并启用多窗视图', () => {
    const defaults = usePreferences.getInitialState();

    expect(defaults.railCollapsed).toBe(true);
    expect(defaults.windowMode).toBe(true);
  });
});

describe('插件源安装选项', () => {
  beforeEach(() => {
    window.localStorage.clear();
  });

  it('写入本地偏好后可从存储读回', () => {
    usePreferences.getState().setFeedAllowUnsigned(true);
    usePreferences.getState().setFeedConfirmSystem(true);
    const stored = JSON.parse(window.localStorage.getItem('furion.sandbox.preferences') ?? '{}') as {
      state?: Record<string, unknown>;
    };

    expect(stored.state?.feedAllowUnsigned).toBe(true);
    expect(stored.state?.feedConfirmSystem).toBe(true);
    usePreferences.setState({ feedAllowUnsigned: false, feedConfirmSystem: false });
  });
});

describe('语言偏好持久化', () => {
  beforeEach(() => {
    window.localStorage.clear();
    usePreferences.setState({ theme: 'system' });
  });

  it('persistLocale 直接写入根入口读取的语言键', () => {
    persistLocale('en');

    expect(window.localStorage.getItem(PREFERENCE_KEYS.locale)).toBe('en');
  });

  it('重复调用幂等且不抛错', () => {
    expect(() => persistLocale('en')).not.toThrow();
    expect(() => persistLocale('zh-CN')).not.toThrow();
    expect(window.localStorage.getItem(PREFERENCE_KEYS.locale)).toBe('zh-CN');
  });

  it('主题偏好写入首屏脚本读取的独立键', () => {
    usePreferences.getState().setTheme('dark');

    expect(window.localStorage.getItem(PREFERENCE_KEYS.theme)).toBe('dark');
    expect(usePreferences.getState().theme).toBe('dark');
    expect(document.documentElement.getAttribute('data-theme')).toBe('dark');

    usePreferences.getState().setTheme('system');
    expect(document.documentElement.hasAttribute('data-theme')).toBe(false);
  });
});
