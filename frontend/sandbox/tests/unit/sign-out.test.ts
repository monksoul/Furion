import { afterEach, describe, expect, it, vi } from 'vitest';
import { signOut } from '@/lib/auth/sign-out';
import { applyTokens, clearSession, hasRefreshToken } from '@/lib/auth/session';
import { useSession } from '@/stores/session';
import { useTasks, type TaskRecord } from '@/stores/tasks';

const future = new Date(Date.now() + 3_600_000).toISOString();

const task: TaskRecord = {
  id: 'task-1',
  kind: 'install',
  targetId: null,
  targetLabel: 'demo',
  status: 'success',
  stage: 'stage.completed',
  startedAt: Date.now(),
  finishedAt: Date.now(),
  error: null,
  trust: null,
  identity: null,
  resultPlugins: [],
  resultState: null,
  receipt: null,
  versionBefore: null,
  options: {},
  file: null,
  canCancel: false,
};

describe('退出登录', () => {
  afterEach(() => {
    clearSession();
    window.localStorage.clear();
    window.sessionStorage.clear();
    useTasks.setState({ tasks: [] });
    vi.unstubAllGlobals();
  });

  it('清空会话与任务队列，撤销失败时写入一次性提示', async () => {
    applyTokens({ accessToken: 'access', refreshToken: 'refresh', accessTokenExpiresAtUtc: future }, 'furion-identity');
    useTasks.setState({ tasks: [task] });
    useSession.getState().setBooting();
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => new Response(null, { status: 503 })),
    );

    const result = await signOut();

    expect(result.revoked).toBe(false);
    expect(hasRefreshToken()).toBe(false);
    expect(useTasks.getState().tasks).toEqual([]);
    expect(useSession.getState().status).toBe('anonymous');
    expect(window.sessionStorage.getItem('furion.sandbox.flash')).toBe('auth.revokeFailed');
  });

  it('没有可撤销的令牌时不写撤销失败提示', async () => {
    useSession.getState().setBooting();
    const fetchMock = vi.fn();
    vi.stubGlobal('fetch', fetchMock);

    const result = await signOut();

    expect(result.revoked).toBe(false);
    expect(fetchMock).not.toHaveBeenCalled();
    expect(window.sessionStorage.getItem('furion.sandbox.flash')).toBeNull();
  });
});
