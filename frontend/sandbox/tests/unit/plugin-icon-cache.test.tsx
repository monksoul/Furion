import { renderHook, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { usePluginIcon } from '@/hooks/use-plugin-icon';
import { applyTestTokens, resetConsoleSession } from '../support/render';

describe('插件图标共享缓存', () => {
  let createObjectUrl: ReturnType<typeof vi.spyOn>;
  let revokeObjectUrl: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    applyTestTokens();
    createObjectUrl = vi.spyOn(URL, 'createObjectURL').mockReturnValue('blob:plugin-icon');
    revokeObjectUrl = vi.spyOn(URL, 'revokeObjectURL').mockImplementation(() => undefined);
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    createObjectUrl.mockRestore();
    revokeObjectUrl.mockRestore();
    resetConsoleSession();
  });

  it('相同图标地址的多个使用方只请求一次并共享对象地址', async () => {
    const fetchMock = vi.fn(
      async () => new Response('icon', { status: 200, headers: { 'content-type': 'image/svg+xml' } }),
    );
    vi.stubGlobal('fetch', fetchMock);

    const first = renderHook(() => usePluginIcon('/furion/icons/demo.svg'));
    const second = renderHook(() => usePluginIcon('/furion/icons/demo.svg'));

    await waitFor(() => expect(first.result.current).toBe('blob:plugin-icon'));
    await waitFor(() => expect(second.result.current).toBe('blob:plugin-icon'));
    expect(fetchMock).toHaveBeenCalledTimes(1);

    first.unmount();
    expect(revokeObjectUrl).not.toHaveBeenCalled();
    second.unmount();
    await waitFor(() => expect(revokeObjectUrl).toHaveBeenCalledWith('blob:plugin-icon'));
  });
});
