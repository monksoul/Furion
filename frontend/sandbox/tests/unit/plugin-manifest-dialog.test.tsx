import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { PluginManifestDialog } from '@/components/plugins/PluginManifestDialog';
import { applyTestTokens, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';

const MANIFEST = {
  pluginId: 'demo',
  documents: [
    {
      fileName: 'furion-plugin.json',
      culture: null,
      content: '{"id":"demo","name":"Demo","version":"1.0.0"}',
    },
    {
      fileName: 'furion-plugin.zh-CN.json',
      culture: 'zh-CN',
      content: '{"name":"示例插件"}',
    },
  ],
};

function renderDialog(pluginId: string | null = 'demo') {
  const onOpenChange = vi.fn();
  renderWithIntl(<PluginManifestDialog pluginId={pluginId} onOpenChange={onOpenChange} />);
  return { onOpenChange };
}

describe('插件清单对话框', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
  });

  it('展示基础清单并支持切换到多语言覆盖文件', async () => {
    stubApi([{ path: '/plugins/demo/manifest', body: MANIFEST }]);
    renderDialog();

    expect(await screen.findByRole('heading', { name: zhCN.plugins.manifest.title })).toBeInTheDocument();
    await waitFor(() => expect(document.body.textContent).toContain('"version": "1.0.0"'));

    const selector = await screen.findByRole('combobox', { name: zhCN.plugins.manifest.fileLabel });
    expect(selector).toHaveTextContent('furion-plugin.json');
    await userEvent.click(selector);
    await userEvent.click(await screen.findByRole('option', { name: /furion-plugin\.zh-CN\.json/ }));

    expect(await screen.findByText(zhCN.plugins.manifest.localizedHint)).toBeInTheDocument();
    await waitFor(() => expect(document.body.textContent).toContain('示例插件'));
  });

  it('没有可读清单文件时显示空态', async () => {
    stubApi([{ path: '/plugins/demo/manifest', body: { pluginId: 'demo', documents: [] } }]);
    renderDialog();

    expect(await screen.findByText(zhCN.plugins.manifest.emptyTitle)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.manifest.emptyDescription)).toBeInTheDocument();
  });

  it('请求失败时展示可重试错误态', async () => {
    stubApi([{ path: '/plugins/demo/manifest', body: { code: 'server_error' }, status: 500 }]);
    renderDialog();

    expect(await screen.findByRole('button', { name: zhCN.common.retry })).toBeInTheDocument();
  });

  it('关闭状态不请求清单接口', async () => {
    const requested = stubApi([{ path: '/plugins/demo/manifest', body: MANIFEST }]);
    renderDialog(null);

    await waitFor(() => expect(requested).toHaveLength(0));
    expect(screen.queryByRole('heading', { name: zhCN.plugins.manifest.title })).not.toBeInTheDocument();
  });
});
