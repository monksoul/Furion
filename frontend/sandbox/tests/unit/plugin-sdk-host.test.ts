import { describe, expect, it, vi } from 'vitest';
import { createHostBridge } from '@furion/plugin-sdk';

describe('插件 SDK 宿主桥', () => {
  it('refresh 请求强制续期而不是复用旧令牌', async () => {
    const postMessage = vi.fn();
    const contentWindow = { postMessage } as unknown as Window;
    const bridge = createHostBridge({
      window,
      targetWindow: () => contentWindow,
      getContext: () => ({
        auth: {
          accessToken: 'old-token',
          expiresAt: new Date(Date.now() + 3_600_000).toISOString(),
          user: { username: 'furion', displayName: 'Furion', roles: ['admin'] },
        },
        locale: 'zh-CN',
        theme: 'system',
      }),
      refreshAuth: async () => ({
        accessToken: 'new-token',
        expiresAt: new Date(Date.now() + 3_600_000).toISOString(),
        user: { username: 'furion', displayName: 'Furion', roles: ['admin'] },
      }),
    });

    window.dispatchEvent(
      new MessageEvent('message', {
        data: { channel: 'furion:plugin-context', version: 1, action: 'refresh', requestId: 'refresh-1' },
        origin: window.location.origin,
        source: contentWindow,
      }),
    );

    await vi.waitFor(() =>
      expect(postMessage).toHaveBeenCalledWith(
        expect.objectContaining({
          action: 'context',
          requestId: 'refresh-1',
          context: expect.objectContaining({
            auth: expect.objectContaining({ accessToken: 'new-token' }),
          }),
        }),
        window.location.origin,
      ),
    );
    bridge.dispose();
  });
});
