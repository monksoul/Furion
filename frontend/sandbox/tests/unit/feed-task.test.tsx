import { act, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { usePreferences } from '@/stores/preferences';
import { useTasks } from '@/stores/tasks';
import { useUi } from '@/stores/ui';
import { applyTestTokens, resetConsoleSession, signIn } from '../support/render';
import { jsonResponse } from '../support/api';
import { ENABLED_DETAIL, ENABLED_ROW, EMPTY_LEDGERS, renderTaskActions } from './task-actions-harness';

interface RecordedRequest {
  method: string;
  url: string;
  body: string | null;
}

function recordRequests(routes: Array<{ method?: string; path: string; status?: number; body: unknown }>) {
  const requests: RecordedRequest[] = [];
  const consumed = new Set<number>();
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
      const method = init?.method ?? 'GET';
      requests.push({ method, url, body: typeof init?.body === 'string' ? init.body : null });
      const index = routes.findIndex(
        (candidate, position) =>
          !consumed.has(position) &&
          url.includes(candidate.path) &&
          (candidate.method === undefined || candidate.method === method),
      );
      if (index < 0) return jsonResponse({ code: 'test.not_found', detail: 'No route: ' + method + ' ' + url }, 404);
      const route = routes[index];
      if (route === undefined) return jsonResponse({ code: 'test.not_found' }, 404);
      consumed.add(index);
      return jsonResponse(route.body, route.status ?? 200);
    }),
  );
  return requests;
}

function onlyTask() {
  const task = useTasks.getState().tasks[0];
  if (task === undefined) throw new Error('task missing');
  return task;
}

describe('插件源任务', () => {
  beforeEach(() => {
    applyTestTokens();
    useTasks.setState({ tasks: [] });
    useUi.setState({ attentionOpen: false, taskTrayOpen: false });
    usePreferences.setState({ feedAllowUnsigned: false, feedConfirmSystem: false });
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    useTasks.setState({ tasks: [] });
    useUi.setState({ taskTrayOpen: false });
    usePreferences.setState({ feedAllowUnsigned: false, feedConfirmSystem: false });
  });

  it('从源安装创建任务、请求源端点并回读回执', async () => {
    const requests = recordRequests([
      { method: 'POST', path: 'plugins/sources/src-1/install', body: { plugins: ['demo'], state: 'completed' } },
      { path: 'plugins/demo', body: ENABLED_DETAIL },
      ...EMPTY_LEDGERS,
      { path: '/plugins', body: { items: [ENABLED_ROW] } },
    ]);
    const { result } = renderTaskActions();

    let taskId = '';
    act(() => {
      taskId = result.current.startFeedPackage(
        'install',
        { sourceId: 'src-1', pluginId: 'demo', version: '1.0.0', label: 'Demo', versionBefore: null },
        { allowUnsigned: true, confirmSystem: false },
      );
    });

    await waitFor(() => expect(onlyTask()?.status).toBe('success'));
    const task = onlyTask();
    expect(task.id).toBe(taskId);
    expect(task.kind).toBe('install');
    expect(task.feed).toEqual({ sourceId: 'src-1', pluginId: 'demo', version: '1.0.0' });
    expect(task.targetId).toBe('demo');
    expect(task.receipt?.messageKey).toBe('task.receipt.installed');
    const post = requests.find((entry) => entry.method === 'POST');
    expect(post?.url).toContain('plugins/sources/src-1/install');
    expect(post?.url).toContain('allowUnsigned=true');
    expect(post?.url).not.toContain('confirmSystem');
    expect(post?.body).toBe(JSON.stringify({ pluginId: 'demo', version: '1.0.0' }));
  });

  it('降级请求带 allowDowngrade 并创建升级任务', async () => {
    const requests = recordRequests([
      { method: 'POST', path: 'plugins/sources/src-1/upgrade', body: { plugins: ['demo'], state: 'completed' } },
      { path: 'plugins/demo', body: ENABLED_DETAIL },
      ...EMPTY_LEDGERS,
      { path: '/plugins', body: { items: [ENABLED_ROW] } },
    ]);
    const { result } = renderTaskActions();

    act(() => {
      result.current.startFeedPackage(
        'upgrade',
        { sourceId: 'src-1', pluginId: 'demo', version: '1.0.0', label: 'Demo', versionBefore: '2.0.0' },
        { allowDowngrade: true },
      );
    });

    await waitFor(() => expect(onlyTask()?.status).toBe('success'));
    const task = onlyTask();
    expect(task.kind).toBe('upgrade');
    expect(task.versionBefore).toBe('2.0.0');
    expect(task.receipt?.outcome).toBe('completed');
    const post = requests.find((entry) => entry.method === 'POST');
    expect(post?.url).toContain('plugins/sources/src-1/upgrade');
    expect(post?.url).toContain('allowDowngrade=true');
    expect(post?.body).toBe(JSON.stringify({ pluginId: 'demo', version: '1.0.0' }));
  });

  it('作者不受信时进入任务卡确认，批准后带 approve 重试', async () => {
    const requests = recordRequests([
      {
        method: 'POST',
        path: 'plugins/sources/src-1/install',
        status: 409,
        body: {
          pluginId: 'demo',
          fingerprint: 'A'.repeat(64),
          signer: 'Furion',
          code: 'plugin.trust_untrusted',
          message: 'The package author is not trusted.',
        },
      },
      { method: 'POST', path: 'plugins/sources/src-1/install', body: { plugins: ['demo'], state: 'completed' } },
      { path: 'plugins/demo', body: ENABLED_DETAIL },
      ...EMPTY_LEDGERS,
      { path: '/plugins', body: { items: [ENABLED_ROW] } },
    ]);
    const { result } = renderTaskActions();

    act(() => {
      result.current.startFeedPackage(
        'install',
        { sourceId: 'src-1', pluginId: 'demo', version: '1.0.0', label: 'Demo', versionBefore: null },
        {},
      );
    });

    await waitFor(() => expect(onlyTask()?.status).toBe('needs-trust'));
    const pending = onlyTask();
    expect(pending.trust?.fingerprint).toBe('A'.repeat(64));
    expect(useUi.getState().taskTrayOpen).toBe(true);

    act(() => {
      result.current.retryTrust(pending.id);
    });

    await waitFor(() => expect(onlyTask()?.status).toBe('success'));
    const posts = requests.filter((entry) => entry.method === 'POST');
    expect(posts).toHaveLength(2);
    expect(posts[1]?.url).toContain('approve=true');
  });

  it('源不可达时任务记录错误码并打开任务托盘', async () => {
    recordRequests([
      {
        method: 'POST',
        path: 'plugins/sources/src-1/install',
        status: 503,
        body: { code: 'plugin.feed.unreachable', detail: 'The plugin package source is unreachable.' },
      },
    ]);
    const { result } = renderTaskActions();

    act(() => {
      result.current.startFeedPackage(
        'install',
        { sourceId: 'src-1', pluginId: 'demo', version: '1.0.0', label: 'Demo', versionBefore: null },
        {},
      );
    });

    await waitFor(() => expect(onlyTask()?.status).toBe('error'));
    const task = onlyTask();
    expect(task.stage).toBe('stage.installFailed');
    expect(task.error?.code).toBe('plugin.feed.unreachable');
    expect(task.error?.messageKey).toBe('errors.feedUnreachable.message');
    expect(task.error?.nextStepKey).toBe('errors.feedUnreachable.next');
    expect(useUi.getState().taskTrayOpen).toBe(true);
  });

  it('失败后重试仍从源端点执行，不要求重新选择文件', async () => {
    const requests = recordRequests([
      {
        method: 'POST',
        path: 'plugins/sources/src-1/install',
        status: 503,
        body: { code: 'plugin.feed.unreachable', detail: 'The plugin package source is unreachable.' },
      },
      { method: 'POST', path: 'plugins/sources/src-1/install', body: { plugins: ['demo'], state: 'completed' } },
      { path: 'plugins/demo', body: ENABLED_DETAIL },
      ...EMPTY_LEDGERS,
      { path: '/plugins', body: { items: [ENABLED_ROW] } },
    ]);
    const { result } = renderTaskActions();

    act(() => {
      result.current.startFeedPackage(
        'install',
        { sourceId: 'src-1', pluginId: 'demo', version: '1.0.0', label: 'Demo', versionBefore: null },
        {},
      );
    });

    await waitFor(() => expect(onlyTask().status).toBe('error'));
    const failed = onlyTask();
    expect(failed.file).toBeNull();
    expect(failed.feed).toEqual({ sourceId: 'src-1', pluginId: 'demo', version: '1.0.0' });

    act(() => {
      result.current.retryPackage(failed.id);
    });

    await waitFor(() => expect(onlyTask().status).toBe('success'));
    const posts = requests.filter((entry) => entry.method === 'POST');
    expect(posts).toHaveLength(2);
  });

  it('失败重试时应用最新的安装选项', async () => {
    signIn();
    const requests = recordRequests([
      {
        method: 'POST',
        path: 'plugins/sources/src-1/upgrade',
        status: 400,
        body: { code: 'plugin.system_protected', detail: 'The plugin is a system plugin.' },
      },
      { method: 'POST', path: 'plugins/sources/src-1/upgrade', body: { plugins: ['demo'], state: 'completed' } },
      { path: 'plugins/demo', body: ENABLED_DETAIL },
      ...EMPTY_LEDGERS,
      { path: '/plugins', body: { items: [ENABLED_ROW] } },
    ]);
    const { result } = renderTaskActions();

    act(() => {
      result.current.startFeedPackage(
        'upgrade',
        { sourceId: 'src-1', pluginId: 'demo', version: '2.0.0', label: 'Demo', versionBefore: '1.0.0' },
        { allowUnsigned: false, confirmSystem: false },
      );
    });
    await waitFor(() => expect(onlyTask().status).toBe('error'));
    const posts = requests.filter((entry) => entry.method === 'POST');
    expect(posts[0]?.url).not.toContain('confirmSystem');

    usePreferences.setState({ feedAllowUnsigned: true, feedConfirmSystem: true });
    act(() => {
      result.current.retryPackage(onlyTask().id);
    });

    await waitFor(() => expect(onlyTask().status).toBe('success'));
    const retried = requests.filter((entry) => entry.method === 'POST')[1];
    expect(retried?.url).toContain('allowUnsigned=true');
    expect(retried?.url).toContain('confirmSystem=true');
    expect(onlyTask().options.allowUnsigned).toBe(true);
    expect(onlyTask().options.confirmSystem).toBe(true);
  });

  it('无受信权限时重试不发送特权安装选项', async () => {
    signIn({ pluginsTrust: false, pluginsManage: false });
    usePreferences.setState({ feedAllowUnsigned: true, feedConfirmSystem: true });
    const requests = recordRequests([
      {
        method: 'POST',
        path: 'plugins/sources/src-1/install',
        status: 503,
        body: { code: 'plugin.feed.unreachable', detail: 'The plugin package source is unreachable.' },
      },
      { method: 'POST', path: 'plugins/sources/src-1/install', body: { plugins: ['demo'], state: 'completed' } },
      { path: 'plugins/demo', body: ENABLED_DETAIL },
      ...EMPTY_LEDGERS,
      { path: '/plugins', body: { items: [ENABLED_ROW] } },
    ]);
    const { result } = renderTaskActions();

    act(() => {
      result.current.startFeedPackage(
        'install',
        { sourceId: 'src-1', pluginId: 'demo', version: '1.0.0', label: 'Demo', versionBefore: null },
        { allowUnsigned: false, confirmSystem: false },
      );
    });
    await waitFor(() => expect(onlyTask().status).toBe('error'));

    act(() => {
      result.current.retryPackage(onlyTask().id);
    });

    await waitFor(() => expect(onlyTask().status).toBe('success'));
    const retried = requests.filter((entry) => entry.method === 'POST')[1];
    expect(retried?.url).not.toContain('allowUnsigned');
    expect(retried?.url).not.toContain('confirmSystem');
  });
});
