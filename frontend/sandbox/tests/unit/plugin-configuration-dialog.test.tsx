import { fireEvent, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { PluginConfigurationDialog } from '@/components/plugins/PluginConfigurationDialog';
import { jsonResponse } from '../support/api';
import { applyTestTokens, renderWithIntl, resetConsoleSession, signIn } from '../support/render';

const T = zhCN.plugins.configuration;

function nestedDocument(levels: number): string {
  let value: unknown = 1;
  for (let index = 0; index < levels; index += 1) {
    value = { a: value };
  }
  return JSON.stringify(value);
}

function stubConfiguration(options: { putDeferred?: boolean } = {}) {
  const state = { resolvePut: null as ((response: Response) => void) | null };
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
      const method = init?.method ?? 'GET';
      if (url.includes('/configuration') && method === 'PUT') {
        if (options.putDeferred === true) {
          return await new Promise<Response>((resolve) => {
            state.resolvePut = resolve;
          });
        }
        return jsonResponse({ pluginId: 'demo', changed: true });
      }
      if (url.includes('/configuration')) {
        return jsonResponse({ pluginId: 'demo', json: '{}', secretKeys: [], storage: 'file' });
      }
      return jsonResponse({ code: 'test.not_found' }, 404);
    }),
  );
  return state;
}

describe('插件配置对话框校验', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn({ settingsView: true, settingsManage: true });
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
  });

  it('嵌套超过宿主上限时在本地提示且禁止保存', async () => {
    stubConfiguration();
    renderWithIntl(<PluginConfigurationDialog pluginId="demo" onOpenChange={() => {}} />);

    const editor = await screen.findByLabelText(T.editorLabel);
    fireEvent.change(editor, { target: { value: nestedDocument(33) } });
    expect(await screen.findByText(T.tooDeep.replace('{limit}', '32'))).toBeInTheDocument();
    expect(screen.getByRole('button', { name: T.save })).toHaveAttribute('aria-disabled', 'true');
  });

  it('属性名含冒号或为空时在本地提示且禁止保存', async () => {
    stubConfiguration();
    renderWithIntl(<PluginConfigurationDialog pluginId="demo" onOpenChange={() => {}} />);

    const editor = await screen.findByLabelText(T.editorLabel);
    fireEvent.change(editor, { target: { value: '{"a:b":1}' } });
    expect(await screen.findByText(T.invalidKey)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: T.save })).toHaveAttribute('aria-disabled', 'true');

    fireEvent.change(editor, { target: { value: '{" ":1}' } });
    expect(await screen.findByText(T.invalidKey)).toBeInTheDocument();
  });

  it('提交中锁定编辑区、取消与保存，避免关闭后丢失新输入', async () => {
    const state = stubConfiguration({ putDeferred: true });
    const onOpenChange = vi.fn();
    renderWithIntl(<PluginConfigurationDialog pluginId="demo" onOpenChange={onOpenChange} />);

    const editor = await screen.findByLabelText(T.editorLabel);
    fireEvent.change(editor, { target: { value: '{"a":1}' } });
    await userEvent.click(screen.getByRole('button', { name: T.save }));
    await waitFor(() => expect(state.resolvePut).not.toBeNull());

    expect(editor).toHaveAttribute('readonly');
    expect(screen.getByRole('button', { name: zhCN.common.cancel })).toHaveAttribute('aria-disabled', 'true');
    expect(screen.getByRole('button', { name: T.format })).toHaveAttribute('aria-disabled', 'true');

    state.resolvePut?.(jsonResponse({ pluginId: 'demo', changed: true }));
    await waitFor(() => expect(onOpenChange).toHaveBeenCalledWith(false));
  });
});
