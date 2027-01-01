import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { RuntimeView } from '@/components/runtime/RuntimeView';
import { ScriptsView } from '@/components/runtime/scripts/ScriptsView';
import { applyTestTokens, renderWithIntl, resetConsoleSession, signIn } from '../support/render';

const queryStore = vi.hoisted(() => {
  const listeners = new Set<() => void>();
  let params = new URLSearchParams();
  return {
    get: () => params,
    set: (next: URLSearchParams) => {
      params = next;
      for (const listener of listeners) listener();
    },
    subscribe: (listener: () => void) => {
      listeners.add(listener);
      return () => {
        listeners.delete(listener);
      };
    },
  };
});
vi.mock('@/lib/query', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/lib/query')>();
  const { useSyncExternalStore } = await import('react');
  return {
    ...actual,
    useQueryParams: () => useSyncExternalStore(queryStore.subscribe, queryStore.get),
    writeQuery: (mutate: (params: URLSearchParams) => void) => {
      const next = new URLSearchParams(queryStore.get());
      mutate(next);
      queryStore.set(next);
    },
  };
});

const T = zhCN.runtime.scripts;

interface RecordedCall {
  url: string;
  method: string;
  body: string | null;
}

interface StubOptions {
  writeStatus?: number;
}

function stubScriptsApi(initialItems: unknown[], options: StubOptions = {}): RecordedCall[] {
  const calls: RecordedCall[] = [];
  const writeStatus = options.writeStatus ?? 200;
  let items = initialItems;
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
      const method = init?.method ?? 'GET';
      calls.push({ url, method, body: typeof init?.body === 'string' ? init.body : null });
      if (url.includes('/frontend/scripts') && method === 'PUT') {
        if (writeStatus !== 200) {
          return new Response(JSON.stringify({ code: 'test.unavailable' }), {
            status: writeStatus,
            headers: { 'content-type': 'application/json' },
          });
        }
        const parsed = JSON.parse(String(init?.body)) as { items: unknown[] };
        items = parsed.items;
        return new Response(JSON.stringify({ changed: true, changedKeys: 3 }), {
          status: 200,
          headers: { 'content-type': 'application/json' },
        });
      }
      if (url.includes('/frontend/scripts')) {
        return new Response(JSON.stringify({ items, storage: 'file' }), {
          status: 200,
          headers: { 'content-type': 'application/json' },
        });
      }
      if (url.includes('/plugins')) {
        return new Response(JSON.stringify({ items: [] }), {
          status: 200,
          headers: { 'content-type': 'application/json' },
        });
      }
      if (url.includes('/frontend')) {
        return new Response(JSON.stringify({ apiPrefix: '/furion', brainVersion: '6.0.0', plugins: [] }), {
          status: 200,
          headers: { 'content-type': 'application/json' },
        });
      }
      if (url.includes('/settings')) {
        return new Response(JSON.stringify({ entries: [], storage: 'file' }), {
          status: 200,
          headers: { 'content-type': 'application/json' },
        });
      }
      return new Response(JSON.stringify({ code: 'test.not_found' }), { status: 404 });
    }),
  );
  return calls;
}

function lastPut(calls: RecordedCall[]): Array<Record<string, unknown>> {
  const put = calls.find((call) => call.method === 'PUT');
  const body = JSON.parse(put?.body ?? '{}') as { items: Array<Record<string, unknown>> };
  return body.items;
}

describe('运行时脚本注入', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
    queryStore.set(new URLSearchParams());
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
  });

  it('按行展示脚本并在对话框中立即保存添加的条目', async () => {
    const calls = stubScriptsApi([
      { title: '已有脚本', targetPluginId: 'demo', placement: 'body', content: '<script>existing()</script>' },
    ]);
    renderWithIntl(<ScriptsView createTick={1} />);

    const list = within(await screen.findByRole('list'));
    expect(list.getByText('已有脚本')).toBeInTheDocument();
    expect(list.getByText(T.placementBody)).toBeInTheDocument();
    expect(list.getByText('demo')).toBeInTheDocument();
    expect(list.getByText('27 字符')).toBeInTheDocument();
    expect(screen.getByText(T.subtitle)).toBeInTheDocument();
    expect(screen.queryByText(/文件存储/)).toBeNull();

    const field = await screen.findByLabelText(T.contentLabel);
    expect(screen.queryByText(T.emptyContent)).toBeNull();
    await userEvent.type(field, '<script>added()</script>');
    await userEvent.click(screen.getByRole('button', { name: zhCN.common.save }));

    await waitFor(() => expect(calls.some((call) => call.method === 'PUT')).toBe(true));
    const items = lastPut(calls);
    expect(items.map((item) => item.content)).toEqual(['<script>existing()</script>', '<script>added()</script>']);
    expect(items[1]?.placement).toBe('head');
    expect(items[1]?.targetPluginId).toBeNull();
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  });

  it('编辑已有脚本后保存标题', async () => {
    const calls = stubScriptsApi([
      { title: null, targetPluginId: null, placement: 'head', content: '<script>x()</script>' },
    ]);
    renderWithIntl(<ScriptsView createTick={0} />);

    expect(await screen.findByText('脚本 1')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: T.edit }));
    const titleField = await screen.findByLabelText(/标题/);
    expect(titleField).toHaveValue('');
    await userEvent.type(titleField, '百度统计');

    await userEvent.click(screen.getByRole('button', { name: zhCN.common.save }));
    await waitFor(() => expect(calls.some((call) => call.method === 'PUT')).toBe(true));
    expect(lastPut(calls)).toEqual([
      { title: '百度统计', targetPluginId: null, placement: 'head', content: '<script>x()</script>' },
    ]);
  });

  it('空清单显示空态且空内容在提交时才报错', async () => {
    const calls = stubScriptsApi([]);
    renderWithIntl(<ScriptsView createTick={1} />);

    expect(await screen.findByText(T.emptyTitle)).toBeInTheDocument();
    const field = await screen.findByLabelText(T.contentLabel);
    expect(screen.queryByText(T.emptyContent)).toBeNull();

    await userEvent.click(screen.getByRole('button', { name: zhCN.common.save }));
    expect(await screen.findByText(T.emptyContent)).toBeInTheDocument();
    expect(calls.some((call) => call.method === 'PUT')).toBe(false);

    await userEvent.type(field, '<script>ok()</script>');
    await userEvent.click(screen.getByRole('button', { name: zhCN.common.save }));
    await waitFor(() => expect(calls.some((call) => call.method === 'PUT')).toBe(true));
    expect(lastPut(calls)).toHaveLength(1);
  });

  it('保存失败保留输入并提示改动未应用', async () => {
    stubScriptsApi([{ title: null, targetPluginId: null, placement: 'head', content: '<script>before()</script>' }], {
      writeStatus: 503,
    });
    renderWithIntl(<ScriptsView createTick={0} />);

    await screen.findByText('脚本 1');
    await userEvent.click(screen.getByRole('button', { name: T.edit }));
    const field = await screen.findByLabelText(T.contentLabel);
    await userEvent.clear(field);
    await userEvent.type(field, '<script>after()</script>');
    await userEvent.click(screen.getByRole('button', { name: zhCN.common.save }));

    expect(await screen.findByText(zhCN.runtime.writeNotApplied)).toBeInTheDocument();
    expect(screen.getByLabelText(T.contentLabel)).toHaveValue('<script>after()</script>');
    expect(screen.getByRole('button', { name: zhCN.common.save })).toBeInTheDocument();
  });

  it('删除前需要确认并立即保存剩余脚本', async () => {
    const calls = stubScriptsApi([
      { title: '甲', targetPluginId: null, placement: 'head', content: '<script>a()</script>' },
      { title: '乙', targetPluginId: null, placement: 'body', content: '<script>b()</script>' },
    ]);
    renderWithIntl(<ScriptsView createTick={0} />);

    expect(await screen.findByText('甲')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: '脚本 甲 的更多操作' }));
    await userEvent.click(await screen.findByRole('menuitem', { name: T.remove }));
    expect(await screen.findByText(T.removeTitle)).toBeInTheDocument();
    expect(calls.some((call) => call.method === 'PUT')).toBe(false);

    const dialog = await screen.findByRole('alertdialog');
    await userEvent.click(within(dialog).getByRole('button', { name: T.remove }));
    await waitFor(() => expect(calls.some((call) => call.method === 'PUT')).toBe(true));
    expect(lastPut(calls).map((item) => item.title)).toEqual(['乙']);
  });

  it('缺少 plugins.view 时脚本视图不请求插件列表与引导载荷，保留目标标识', async () => {
    signIn({ settingsView: true, settingsManage: true, pluginsView: false });
    const calls = stubScriptsApi([
      { title: '按插件注入', targetPluginId: 'demo', placement: 'head', content: '<script>x()</script>' },
    ]);
    renderWithIntl(<ScriptsView createTick={0} />);

    expect(await screen.findByText('按插件注入')).toBeInTheDocument();
    expect(screen.getByText('demo')).toBeInTheDocument();
    expect(calls.some((call) => call.url.includes('/plugins'))).toBe(false);
    expect(calls.some((call) => call.url.includes('/frontend') && !call.url.includes('/frontend/scripts'))).toBe(false);
  });

  it('只读账号只提供查看对话框', async () => {
    signIn({ settingsManage: false });
    stubScriptsApi([{ title: '只读脚本', targetPluginId: null, placement: 'head', content: '<script>r()</script>' }]);
    renderWithIntl(<ScriptsView createTick={0} />);

    expect(await screen.findByText('只读脚本')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: T.edit })).toBeNull();
    expect(screen.getByText(zhCN.runtime.manageForbiddenHint)).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: T.view }));
    expect(await screen.findByText(T.viewTitle)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.common.save })).toBeNull();
    expect(screen.getByLabelText(T.contentLabel)).toHaveAttribute('readonly');
  });

  it('关闭添加弹窗后切换页签再切回不会自动重新打开弹窗', async () => {
    queryStore.set(new URLSearchParams('view=scripts'));
    stubScriptsApi([]);
    renderWithIntl(<RuntimeView locale="zh-CN" />);

    await userEvent.click(await screen.findByRole('button', { name: T.add }));
    expect(await screen.findByRole('dialog')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: zhCN.common.cancel }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

    await userEvent.click(screen.getByRole('radio', { name: zhCN.runtime.configView }));
    await userEvent.click(screen.getByRole('radio', { name: zhCN.runtime.scriptsView }));

    expect(await screen.findByText(T.emptyTitle)).toBeInTheDocument();
    expect(screen.queryByRole('dialog')).toBeNull();
  });
});
