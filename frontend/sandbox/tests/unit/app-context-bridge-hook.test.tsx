import { renderHook, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { useAppContextBridge } from '@/hooks/use-app-context-bridge';
import { usePreferences } from '@/stores/preferences';
import { applyTestTokens, resetConsoleSession, signIn } from '../support/render';

describe('应用上下文桥', () => {
  const postMessage = vi.fn();
  const contentWindow = { postMessage } as unknown as Window;
  const iframeRef = { current: { contentWindow } as HTMLIFrameElement };

  beforeEach(() => {
    applyTestTokens();
    signIn();
    usePreferences.setState({ theme: 'dark' });
    postMessage.mockClear();
  });

  afterEach(() => {
    usePreferences.setState({ theme: 'system' });
    resetConsoleSession();
  });

  it('同源 iframe 握手后返回 token、语言与主题', async () => {
    renderHook(() =>
      useAppContextBridge({
        iframeRef,
        appUrl: '/furion/demo/',
        locale: 'zh-CN',
        theme: 'dark',
      }),
    );
    postMessage.mockClear();

    window.dispatchEvent(
      new MessageEvent('message', {
        data: { channel: 'furion:plugin-context', version: 1, action: 'ready' },
        origin: window.location.origin,
        source: contentWindow,
      }),
    );

    await waitFor(() =>
      expect(postMessage).toHaveBeenCalledWith(
        expect.objectContaining({
          channel: 'furion:plugin-context',
          action: 'context',
          context: expect.objectContaining({
            locale: 'zh-CN',
            theme: 'dark',
            auth: expect.objectContaining({
              accessToken: 'access-token',
              user: expect.objectContaining({ username: 'furion' }),
            }),
          }),
        }),
        window.location.origin,
      ),
    );
  });

  it('非同源 iframe 不会收到上下文', async () => {
    renderHook(() =>
      useAppContextBridge({
        iframeRef,
        appUrl: '/furion/demo/',
        locale: 'zh-CN',
        theme: 'dark',
      }),
    );
    postMessage.mockClear();

    window.dispatchEvent(
      new MessageEvent('message', {
        data: { channel: 'furion:plugin-context', version: 1, action: 'ready' },
        origin: 'https://example.com',
        source: contentWindow,
      }),
    );

    await new Promise((resolve) => window.setTimeout(resolve, 0));
    expect(postMessage).not.toHaveBeenCalled();
  });
});
