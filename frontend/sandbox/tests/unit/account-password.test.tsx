import { act, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { AccountView } from '@/components/account/AccountView';
import { assignLocation } from '@/components/account/navigation';
import { hasRefreshToken } from '@/lib/auth/session';
import { buildTaskRecord } from '@/features/tasks/task-updates';
import { useSession } from '@/stores/session';
import { useTasks } from '@/stores/tasks';
import { useUi } from '@/stores/ui';
import { applyTestTokens, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';

vi.mock('@/components/account/navigation', () => ({
  assignLocation: vi.fn(),
  replaceLocation: vi.fn(),
}));

const mockedAssign = vi.mocked(assignLocation);
const CURRENT = 'Valid1!Password';
const NEXT = 'Another1!Password';

async function fillPasswordForm(): Promise<void> {
  renderWithIntl(<AccountView locale="zh-CN" />);
  await userEvent.type(screen.getByLabelText(/^当前口令/), CURRENT);
  await userEvent.type(screen.getByLabelText(/^新口令/), NEXT);
  await userEvent.type(screen.getByLabelText(/^确认新口令/), NEXT);
}

async function submitPasswordForm(): Promise<void> {
  await userEvent.click(screen.getByRole('button', { name: zhCN.account.changePassword }));
}

describe('账户页自助改密', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
    mockedAssign.mockClear();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    useTasks.setState({ tasks: [] });
    useUi.setState({ paletteOpen: false, shortcutsOpen: false, attentionOpen: false, taskTrayOpen: false });
    window.localStorage.clear();
    window.sessionStorage.clear();
  });

  it('当前口令不正确时留在本页并按错误码给出文案', async () => {
    stubApi([
      {
        path: 'profile/password',
        status: 403,
        body: { code: 'furion-identity.user.current_password_incorrect', detail: 'wrong' },
      },
    ]);
    await fillPasswordForm();
    await submitPasswordForm();

    const alerts = await screen.findAllByRole('alert');
    expect(alerts.some((alert) => alert.textContent?.includes(zhCN.errors.currentPassword.message))).toBe(true);
    expect(mockedAssign).not.toHaveBeenCalled();
    expect(useSession.getState().status).toBe('authenticated');
  });

  it('口令策略不满足时展示策略文案', async () => {
    stubApi([
      { path: 'profile/password', status: 400, body: { code: 'furion-identity.user.password_policy', detail: 'weak' } },
    ]);
    await fillPasswordForm();
    await submitPasswordForm();

    expect(await screen.findByText(zhCN.errors.passwordPolicy.message)).toBeInTheDocument();
  });

  it('user.validation_failed 按请求无效文案展示', async () => {
    stubApi([{ path: 'profile/password', status: 400, body: { code: 'user.validation_failed', detail: 'invalid' } }]);
    await fillPasswordForm();
    await submitPasswordForm();

    expect(await screen.findByText(zhCN.errors.invalidRequest.message)).toBeInTheDocument();
  });

  it('提交成功后清空会话、任务与覆盖层、写入一次性提示并回到登录页', async () => {
    const requested = stubApi([{ path: 'profile/password', body: null }]);
    useTasks.setState({
      tasks: [
        buildTaskRecord({
          kind: 'install',
          targetId: null,
          targetLabel: 'previous-account',
          status: 'success',
          stage: 'stage.completed',
        }),
      ],
    });
    useUi.setState({ taskTrayOpen: true });
    await fillPasswordForm();
    await submitPasswordForm();

    await waitFor(() => expect(mockedAssign).toHaveBeenCalledWith('/zh-CN/login/'));
    expect(requested.some((url) => url.includes('furion-identity/profile/password'))).toBe(true);
    expect(hasRefreshToken()).toBe(false);
    expect(useSession.getState().status).toBe('anonymous');
    expect(useTasks.getState().tasks).toEqual([]);
    expect(useUi.getState().taskTrayOpen).toBe(false);
    expect(window.sessionStorage.getItem('furion.sandbox.flash')).toBe('auth.passwordChanged');
  });

  it('两次新口令不一致时前端拦截且不发请求', async () => {
    const requested = stubApi([]);
    renderWithIntl(<AccountView locale="zh-CN" />);
    await userEvent.type(screen.getByLabelText(/^当前口令/), CURRENT);
    await userEvent.type(screen.getByLabelText(/^新口令/), NEXT);
    await userEvent.type(screen.getByLabelText(/^确认新口令/), 'Another2!Password');
    await submitPasswordForm();

    expect(await screen.findByText(zhCN.validation.confirmPasswordMismatch)).toBeInTheDocument();
    expect(requested).toEqual([]);
    expect(mockedAssign).not.toHaveBeenCalled();
  });

  it('提交期间禁用全部输入与按钮', async () => {
    let resolveRequest: ((response: Response) => void) | null = null;
    vi.stubGlobal(
      'fetch',
      vi.fn(
        () =>
          new Promise<Response>((resolve) => {
            resolveRequest = resolve;
          }),
      ),
    );
    renderWithIntl(<AccountView locale="zh-CN" />);
    await userEvent.type(screen.getByLabelText(/^当前口令/), CURRENT);
    await userEvent.type(screen.getByLabelText(/^新口令/), NEXT);
    await userEvent.type(screen.getByLabelText(/^确认新口令/), NEXT);
    await submitPasswordForm();

    await waitFor(() => expect(resolveRequest).not.toBeNull());
    expect(screen.getByRole('button', { name: new RegExp(zhCN.account.changePasswordSubmitting) })).toHaveAttribute(
      'aria-disabled',
      'true',
    );
    expect(screen.getByLabelText(/^当前口令/)).toHaveAttribute('aria-disabled', 'true');

    await act(async () => {
      resolveRequest?.(new Response(null, { status: 204 }));
    });
  });
});
