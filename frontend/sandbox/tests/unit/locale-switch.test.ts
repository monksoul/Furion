import { describe, expect, it } from 'vitest';
import { alternateLocale, swapLocalePath } from '@/lib/locale-switch';

describe('语言切换', () => {
  it('只替换整段语言，不碰挂载前缀与工作区', () => {
    expect(swapLocalePath('/furion/zh-CN/overview/', 'zh-CN', 'en')).toBe('/furion/en/overview/');
    expect(swapLocalePath('/zh-CN/login/', 'zh-CN', 'en')).toBe('/en/login/');
    expect(swapLocalePath('/furion/en/plugins/', 'en', 'zh-CN')).toBe('/furion/zh-CN/plugins/');
  });

  it('语言段在路径首段时同样可替换', () => {
    expect(swapLocalePath('zh-CN/overview/', 'zh-CN', 'en')).toBe('en/overview/');
  });

  it('路径里没有语言段时原样返回，不制造错误地址', () => {
    expect(swapLocalePath('/furion/overview/', 'zh-CN', 'en')).toBe('/furion/overview/');
    expect(swapLocalePath('/', 'zh-CN', 'en')).toBe('/');
  });

  it('不匹配语言前缀的片段不会被误改', () => {
    expect(swapLocalePath('/furion/zh-CN-demo/overview/', 'zh-CN', 'en')).toBe('/furion/zh-CN-demo/overview/');
    expect(swapLocalePath('/furion/plugin-zh-CN/zh-CN/overview/', 'zh-CN', 'en')).toBe(
      '/furion/plugin-zh-CN/en/overview/',
    );
  });

  it('挂载前缀含与目标语言相同的路径段时替换语言段而不是前缀', () => {
    expect(swapLocalePath('/en/en/plugins/', 'en', 'zh-CN')).toBe('/en/zh-CN/plugins/');
    expect(swapLocalePath('/zh-CN/zh-CN/overview/', 'zh-CN', 'en')).toBe('/zh-CN/en/overview/');
  });

  it('在两种受支持语言之间来回', () => {
    expect(alternateLocale('zh-CN')).toBe('en');
    expect(alternateLocale('en')).toBe('zh-CN');
    expect(alternateLocale('fr')).toBe('zh-CN');
  });
});
