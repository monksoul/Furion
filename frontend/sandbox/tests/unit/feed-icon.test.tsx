import { render, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { FeedPackageIcon } from '@/components/plugins/FeedPackageIcon';
import { applyTestTokens, resetConsoleSession } from '../support/render';

describe('插件源图标', () => {
  let createObjectUrl: ReturnType<typeof vi.spyOn>;
  let revokeObjectUrl: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    applyTestTokens();
    createObjectUrl = vi.spyOn(URL, 'createObjectURL').mockReturnValue('blob:feed-icon');
    revokeObjectUrl = vi.spyOn(URL, 'revokeObjectURL').mockImplementation(() => undefined);
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    createObjectUrl.mockRestore();
    revokeObjectUrl.mockRestore();
    resetConsoleSession();
  });

  it('提供图标时按源、插件与版本读取并显示图片', async () => {
    const requested: string[] = [];
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        requested.push(String(input));
        return new Response('icon', { status: 200, headers: { 'content-type': 'image/svg+xml' } });
      }),
    );

    const { container } = render(
      <FeedPackageIcon sourceId="src-1" pluginId="demo" version="1.0.0" hasIcon size={32} />,
    );

    await waitFor(() => expect(container.querySelector('img')).not.toBeNull());
    const image = container.querySelector('img');
    await waitFor(() => expect(image).toHaveAttribute('src', 'blob:feed-icon'));
    expect(requested[0]).toContain('/plugins/sources/src-1/packages/demo/icon?version=1.0.0');
  });

  it('不提供图标时不发请求并显示占位图标', () => {
    const fetchMock = vi.fn();
    vi.stubGlobal('fetch', fetchMock);
    const { container } = render(
      <FeedPackageIcon sourceId="src-1" pluginId="demo" version="1.0.0" hasIcon={false} size={32} />,
    );

    expect(fetchMock).not.toHaveBeenCalled();
    expect(container.querySelector('img')).toBeNull();
    expect(container.querySelector('svg')).not.toBeNull();
  });
});
