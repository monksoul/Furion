import { describe, expect, it } from 'vitest';
import { safeReturnTo } from '@/components/account/LoginView';
import { externalChallengeHref, externalLoginCallbackHref } from '@/components/account/login-model';

const BASE = '/furion/';
const OVERVIEW = '/furion/zh-CN/overview/';

describe('登录回跳地址校验', () => {
  it('缺少回跳地址或为空时回到总览页', () => {
    expect(safeReturnTo(null, BASE, 'zh-CN')).toBe(OVERVIEW);
    expect(safeReturnTo('', BASE, 'zh-CN')).toBe(OVERVIEW);
  });

  it('站内同源路径保留查询串，语言段对齐当前语言', () => {
    expect(safeReturnTo('/furion/en/plugins/?view=detail&id=demo', BASE, 'zh-CN')).toBe(
      '/furion/zh-CN/plugins/?view=detail&id=demo',
    );
    expect(safeReturnTo('/furion/zh-CN/account/', BASE, 'en')).toBe('/furion/en/account/');
  });

  it('语言段已是当前语言时原样返回', () => {
    expect(safeReturnTo('/furion/en/overview/', BASE, 'en')).toBe('/furion/en/overview/');
  });

  it('挂载前缀末尾没有斜杠时仍能识别', () => {
    expect(safeReturnTo('/furion/en/account/', '/furion', 'zh-CN')).toBe('/furion/zh-CN/account/');
  });

  it('外部来源、协议相对地址与非 HTTP 协议回退到总览页', () => {
    expect(safeReturnTo('https://evil.example/furion/zh-CN/overview/', BASE, 'zh-CN')).toBe(OVERVIEW);
    expect(safeReturnTo('//evil.example/furion/zh-CN/overview/', BASE, 'zh-CN')).toBe(OVERVIEW);
    expect(safeReturnTo('javascript:alert(1)', BASE, 'zh-CN')).toBe(OVERVIEW);
  });

  it('挂载前缀之外的站内路径回退到总览页', () => {
    expect(safeReturnTo('/other/zh-CN/overview/', BASE, 'zh-CN')).toBe(OVERVIEW);
  });

  it('指向登录页本身的回跳回退到总览页，避免登录后自循环', () => {
    expect(safeReturnTo('/furion/zh-CN/login/?returnTo=/furion/zh-CN/account/', BASE, 'zh-CN')).toBe(OVERVIEW);
    expect(safeReturnTo('/furion/en/login/', BASE, 'zh-CN')).toBe(OVERVIEW);
  });

  it('指向初始化页的回跳回退到总览页，避免初始化分流自循环', () => {
    expect(safeReturnTo('/furion/zh-CN/setup/', BASE, 'zh-CN')).toBe(OVERVIEW);
    expect(safeReturnTo('/furion/en/setup/?returnTo=/furion/en/account/', BASE, 'zh-CN')).toBe(OVERVIEW);
  });

  it('指向外部登录回调页的回跳回退到总览页', () => {
    expect(safeReturnTo('/furion/zh-CN/login-callback/?returnTo=%2Ffurion%2Fzh-CN%2Faccount%2F', BASE, 'zh-CN')).toBe(
      OVERVIEW,
    );
  });
});

describe('外部登录地址', () => {
  it('回调地址保留原目标，认证入口携带回调地址', () => {
    const callback = externalLoginCallbackHref('/furion/', 'zh-CN', '/furion/zh-CN/plugins/?view=detail&id=demo');
    expect(callback).toBe(
      '/furion/zh-CN/login-callback/?returnTo=%2Ffurion%2Fzh-CN%2Fplugins%2F%3Fview%3Ddetail%26id%3Ddemo',
    );
    expect(externalChallengeHref('acme-sso', '/furion/', callback)).toBe(
      '/furion/auth/acme-sso/challenge?returnTo=' + encodeURIComponent(callback),
    );
  });
});
