import { describe, expect, it } from 'vitest';
import { NOT_FOUND_NAV_SCRIPT } from '@/lib/not-found-nav';

interface FakeLink {
  href: string;
  setAttribute: (name: string, value: string) => void;
}

function runScript(pathname: string, storedLocale: string | null = null): { overview: string; login: string } {
  const links: Record<string, FakeLink> = {};
  for (const id of ['not-found-overview', 'not-found-login']) {
    const link: FakeLink = {
      href: '',
      setAttribute(name: string, value: string) {
        if (name === 'href') link.href = value;
      },
    };
    links[id] = link;
  }
  const windowStub = { location: { pathname } };
  const localStorageStub = { getItem: (key: string) => (key === 'furion.sandbox.locale' ? storedLocale : null) };
  const navigatorStub = { language: 'zh-CN' };
  const documentStub = { getElementById: (id: string) => links[id] ?? null };
  const run = new Function('window', 'localStorage', 'navigator', 'document', NOT_FOUND_NAV_SCRIPT);
  run(windowStub, localStorageStub, navigatorStub, documentStub);
  return { overview: links['not-found-overview']?.href ?? '', login: links['not-found-login']?.href ?? '' };
}

describe('404 页返回链接脚本', () => {
  it('根前缀部署下不会把语言段重复拼进前缀', () => {
    expect(runScript('/zh-CN/unknown-route/')).toEqual({
      overview: '/zh-CN/overview/',
      login: '/zh-CN/login/',
    });
    expect(runScript('/en/unknown-route/')).toEqual({
      overview: '/en/overview/',
      login: '/en/login/',
    });
  });

  it('非根前缀部署保留挂载前缀', () => {
    expect(runScript('/ops/zh-CN/unknown-route/')).toEqual({
      overview: '/ops/zh-CN/overview/',
      login: '/ops/zh-CN/login/',
    });
  });
});
