import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { AccessPasswordDialog } from '@/components/access/AccessPasswordDialog';
import { AccessRoleDialog } from '@/components/access/AccessRoleDialog';
import { AccessSelectionDialog } from '@/components/access/AccessSelectionDialog';
import { AccessUserDialog } from '@/components/access/AccessUserDialog';
import { ApiError } from '@/lib/errors';
import { serverErrorField } from '@/lib/server-field-errors';
import { renderWithIntl } from '../support/render';

describe('访问管理弹窗读取失败保护', () => {
  it('角色分配来源读取失败时禁用保存并展示错误', async () => {
    const saved: string[][] = [];
    const retry = vi.fn();
    renderWithIntl(
      <AccessSelectionDialog
        isOpen
        onOpenChange={() => {}}
        title="分配角色"
        options={[]}
        selected={['3']}
        isLoading={false}
        error={new ApiError({ status: 503, message: 'roles unavailable' })}
        onRetry={retry}
        isSaving={false}
        saveError={null}
        onSave={(ids) => saved.push(ids)}
      />,
    );

    expect(await screen.findByText(zhCN.errors.unavailable.message)).toBeInTheDocument();
    const save = screen.getByRole('button', { name: zhCN.common.save });
    expect(save).toHaveAttribute('aria-disabled', 'true');
    await userEvent.click(save);
    expect(saved).toHaveLength(0);

    await userEvent.click(screen.getByRole('button', { name: zhCN.common.retry }));
    expect(retry).toHaveBeenCalledTimes(1);
  });
});

describe('访问管理表单服务端字段映射', () => {
  const fieldError = (code: string, field: string): ApiError =>
    new ApiError({ status: 409, code, message: code, details: { field } });

  it('从 details.field 或 ValidationProblemDetails 键读取字段名', () => {
    expect(
      serverErrorField(fieldError('furion-identity.user.username_conflict', 'username'), { username: 'username' }),
    ).toBe('username');
    expect(
      serverErrorField(new ApiError({ status: 400, message: 'invalid', details: { fingerprint: ['bad'] } }), {
        fingerprint: 'fingerprint',
      }),
    ).toBe('fingerprint');
    expect(serverErrorField(new ApiError({ status: 500, message: 'x' }), { username: 'username' })).toBeNull();
  });

  it('用户保存失败时把字段错误落到对应输入框并保留错误提示', async () => {
    renderWithIntl(
      <AccessUserDialog
        isOpen
        onOpenChange={() => {}}
        user={null}
        statusLockReason={null}
        isSaving={false}
        saveError={fieldError('furion-identity.user.username_conflict', 'username')}
        onSave={() => {}}
      />,
    );

    const messages = await screen.findAllByText(zhCN.errors.usernameConflict.message);
    expect(messages).toHaveLength(2);
  });

  it('角色与重置口令保存失败时同样映射到对应字段', async () => {
    renderWithIntl(
      <AccessRoleDialog
        isOpen
        onOpenChange={() => {}}
        role={null}
        isSaving={false}
        saveError={fieldError('furion-identity.role.name_conflict', 'name')}
        onSave={() => {}}
      />,
    );
    expect(await screen.findAllByText(zhCN.errors.roleNameConflict.message)).toHaveLength(2);

    renderWithIntl(
      <AccessPasswordDialog
        isOpen
        onOpenChange={() => {}}
        username="alice"
        isSaving={false}
        saveError={fieldError('furion-identity.user.password_policy', 'password')}
        onSave={() => {}}
      />,
    );
    expect(await screen.findAllByText(zhCN.errors.passwordPolicy.message)).toHaveLength(2);
  });
});
