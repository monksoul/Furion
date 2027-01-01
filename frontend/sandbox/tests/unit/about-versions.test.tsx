import type { ReactNode } from 'react';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { NextIntlClientProvider } from 'next-intl';
import { SWRConfig } from 'swr';
import { LayerProvider } from '@astryxdesign/core/Layer';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { AboutView } from '@/components/about/AboutView';
import { DOCS_URL, MARKETPLACE_URL } from '@/lib/constants';
import { formatVersion } from '@/lib/format';
import { setQueryNavigator } from '@/lib/query';
import { SANDBOX_VERSION } from '@/lib/version';
import { applyTestTokens, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';

const EXTRA_ABOUT = {
  openSource: '基于开源 Furion 框架构建，管理控制台以插件形式独立发布。',
} as const;

function renderAbout(ui: ReactNode) {
  return render(
    <NextIntlClientProvider locale="zh-CN" messages={{ ...zhCN, about: { ...zhCN.about, ...EXTRA_ABOUT } }}>
      <SWRConfig value={{ provider: () => new Map(), dedupingInterval: 0 }}>
        <LayerProvider>{ui}</LayerProvider>
      </SWRConfig>
    </NextIntlClientProvider>,
  );
}

const BOOTSTRAP = { apiPrefix: '/furion', brainVersion: '6.0.0+build.9', plugins: [] };

describe('关于页版本信息', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
  });

  afterEach(() => {
    setQueryNavigator(null);
    vi.unstubAllGlobals();
    resetConsoleSession();
  });

  it('显示宿主版本、Sandbox 版本、管理前缀、许可证与开源声明', async () => {
    const requested = stubApi([{ path: '/frontend', body: BOOTSTRAP }]);
    renderAbout(<AboutView />);

    expect(await screen.findByText('6.0.0')).toBeInTheDocument();
    expect(await screen.findByText('/furion')).toBeInTheDocument();
    expect(screen.getByText(formatVersion(SANDBOX_VERSION))).toBeInTheDocument();
    expect(screen.getByText(zhCN.about.licenseValue)).toBeInTheDocument();
    expect(screen.getByText(EXTRA_ABOUT.openSource)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'baiqian' })).toHaveAttribute('href', 'https://baiqian.com');

    const docsLinks = screen.getAllByRole('link', { name: zhCN.about.docs });
    expect(docsLinks.length).toBeGreaterThan(0);
    for (const link of docsLinks) {
      expect(link).toHaveAttribute('href', DOCS_URL);
      expect(link).toHaveAttribute('target', '_blank');
      expect(link.getAttribute('rel')).toContain('noopener');
      expect(link.getAttribute('rel')).toContain('noreferrer');
    }
    const marketplaceLinks = screen.getAllByRole('link', { name: zhCN.about.marketplace });
    expect(marketplaceLinks.length).toBeGreaterThan(0);
    for (const link of marketplaceLinks) {
      expect(link).toHaveAttribute('href', MARKETPLACE_URL);
      expect(link).toHaveAttribute('target', '_blank');
      expect(link.getAttribute('rel')).toContain('noopener');
      expect(link.getAttribute('rel')).toContain('noreferrer');
    }
    expect(requested.some((url) => url.includes('/frontend'))).toBe(true);
  });

  it('首屏显示加载占位', () => {
    stubApi([{ path: '/frontend', body: BOOTSTRAP }]);
    renderAbout(<AboutView />);

    expect(screen.getAllByRole('status').length).toBeGreaterThan(0);
    expect(screen.getByText(formatVersion(SANDBOX_VERSION))).toBeInTheDocument();
    expect(screen.getByText(zhCN.about.licenseValue)).toBeInTheDocument();
    expect(screen.getAllByRole('link', { name: zhCN.about.docs }).length).toBeGreaterThan(0);
  });

  it('宿主版本缺失时降级显示破折号，页面其余内容仍可用', async () => {
    stubApi([{ path: '/frontend', body: { apiPrefix: '/furion', brainVersion: '', plugins: [] } }]);
    renderAbout(<AboutView />);

    expect(await screen.findByText('/furion')).toBeInTheDocument();
    expect(screen.getByText('—')).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent(zhCN.about.title);
  });

  it('宿主返回 503 时显示错误说明与重试', async () => {
    const requested = stubApi([{ path: '/frontend', body: { code: 'test.unavailable' }, status: 503 }]);
    renderAbout(<AboutView />);

    expect(await screen.findByText(zhCN.errors.unavailable.message)).toBeInTheDocument();
    expect(screen.getByText(formatVersion(SANDBOX_VERSION))).toBeInTheDocument();
    expect(screen.getByText(zhCN.about.licenseValue)).toBeInTheDocument();
    expect(screen.getAllByRole('link', { name: zhCN.about.docs }).length).toBeGreaterThan(0);
    const retry = screen.getByRole('button', { name: zhCN.common.retry });
    await userEvent.click(retry);

    await waitFor(() => expect(requested.filter((url) => url.includes('/frontend')).length).toBeGreaterThan(1));
  });

  it('缺少 plugins.view 时不请求引导接口并给出说明', () => {
    signIn({ pluginsView: false });
    const requested = stubApi([]);
    renderAbout(<AboutView />);

    expect(screen.getByText(zhCN.about.bootstrapUnavailable)).toBeInTheDocument();
    expect(requested).toEqual([]);
    expect(screen.queryByText('—')).toBeNull();
    expect(screen.getByText(formatVersion(SANDBOX_VERSION))).toBeInTheDocument();
    expect(screen.getByText(zhCN.about.licenseValue)).toBeInTheDocument();
    expect(screen.getAllByRole('link', { name: zhCN.about.docs }).length).toBeGreaterThan(0);
  });

  it('点击在线升级导航到当前插件升级页', async () => {
    const navigate = vi.fn();
    setQueryNavigator(navigate);
    const requested = stubApi([{ path: '/frontend', body: BOOTSTRAP }]);
    renderAbout(<AboutView />);

    await userEvent.click(await screen.findByRole('button', { name: zhCN.about.upgradeOnline }));

    expect(navigate).toHaveBeenCalledWith('/zh-CN/plugins/?view=upgrade&id=furion-sandbox');
    expect(requested.some((url) => url.includes('/frontend'))).toBe(true);
  });

  it('缺少 plugins.upgrade 时不显示在线升级按钮', () => {
    signIn({ pluginsUpgrade: false });
    stubApi([{ path: '/frontend', body: BOOTSTRAP }]);
    renderAbout(<AboutView />);

    expect(screen.queryByRole('button', { name: zhCN.about.upgradeOnline })).toBeNull();
  });

  it('缺少 plugins.view 但具备 plugins.upgrade 时仍显示在线升级按钮且不读取引导载荷', async () => {
    const navigate = vi.fn();
    setQueryNavigator(navigate);
    signIn({ pluginsView: false, pluginsUpgrade: true });
    const requested = stubApi([]);
    renderAbout(<AboutView />);

    expect(screen.getByText(zhCN.about.bootstrapUnavailable)).toBeInTheDocument();
    const upgrade = screen.getByRole('button', { name: zhCN.about.upgradeOnline });
    await userEvent.click(upgrade);
    expect(navigate).toHaveBeenCalledWith('/zh-CN/plugins/?view=upgrade&id=furion-sandbox');
    expect(requested).toEqual([]);
  });
});
