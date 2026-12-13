import { describe, expect, it } from 'vitest';
import { createPluginContext } from '@furion/plugin-sdk';

describe('插件 SDK 客户端', () => {
  it('独立页面读取本地语言与主题', async () => {
    document.documentElement.lang = 'en';
    document.documentElement.dataset.theme = 'light';

    const context = createPluginContext({ window });
    const snapshot = await context.ready();

    expect(context.isEmbedded).toBe(false);
    expect(snapshot.locale).toBe('en');
    expect(snapshot.theme).toBe('light');
    expect(snapshot.auth).toBeNull();
    context.dispose();
  });

  it('独立页面没有认证令牌', async () => {
    const context = createPluginContext({ window });

    await expect(context.getAccessToken()).rejects.toMatchObject({ code: 'not-authenticated' });
    context.dispose();
  });
});
