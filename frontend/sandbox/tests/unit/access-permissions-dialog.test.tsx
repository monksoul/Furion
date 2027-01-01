import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { AccessPermissionsDialog } from '@/components/access/AccessPermissionsDialog';
import type { AccessPermission } from '@/lib/api/schemas';
import { ApiError } from '@/lib/errors';
import { renderWithIntl } from '../support/render';

const ENTRIES: AccessPermission[] = [
  {
    code: 'furion-identity.users.view',
    pluginId: 'furion-identity',
    shortCode: 'users.view',
    displayName: 'Users view',
    description: null,
  },
  {
    code: 'furion-sandbox.plugins.view',
    pluginId: 'furion-sandbox',
    shortCode: 'plugins.view',
    displayName: 'Plugins view',
    description: null,
  },
];

function renderDialog(): void {
  renderWithIntl(
    <AccessPermissionsDialog
      isOpen
      onOpenChange={() => {}}
      title="分配权限"
      isProtected={false}
      entries={ENTRIES}
      granted={[ENTRIES[0]!.code]}
      isLoading={false}
      error={null}
      isSaving={false}
      saveError={null}
      onSave={() => {}}
    />,
  );
}

describe('权限分配对话框', () => {
  it('权限分组默认收起并可单独展开', async () => {
    renderDialog();

    const identityTrigger = await screen.findByRole('button', { name: /furion-identity/ });
    const sandboxTrigger = screen.getByRole('button', { name: /furion-sandbox/ });
    expect(identityTrigger).toHaveAttribute('aria-expanded', 'false');
    expect(sandboxTrigger).toHaveAttribute('aria-expanded', 'false');
    expect(identityTrigger?.querySelector('[role="separator"]')).not.toBeNull();
    expect(sandboxTrigger?.querySelector('[role="separator"]')).not.toBeNull();

    await userEvent.click(identityTrigger as HTMLButtonElement);
    expect(identityTrigger).toHaveAttribute('aria-expanded', 'true');
    expect(sandboxTrigger).toHaveAttribute('aria-expanded', 'false');
  });

  it('角色持有通配权限时保存保留通配符而不是清空权限', async () => {
    const saved: string[][] = [];
    renderWithIntl(
      <AccessPermissionsDialog
        isOpen
        onOpenChange={() => {}}
        title="分配权限"
        isProtected={false}
        entries={ENTRIES}
        granted={['*']}
        isLoading={false}
        error={null}
        isSaving={false}
        saveError={null}
        onSave={(codes) => saved.push(codes)}
      />,
    );

    expect(await screen.findByText(zhCN.access.wildcardGranted)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: zhCN.common.save }));
    expect(saved[0]).toContain('*');
    expect(saved[0]).toHaveLength(1);
  });

  it('权限目录或已授予权限读取失败时禁用保存并展示重试，不提交空权限', async () => {
    const saved: string[][] = [];
    const retry = vi.fn();
    renderWithIntl(
      <AccessPermissionsDialog
        isOpen
        onOpenChange={() => {}}
        title="分配权限"
        isProtected={false}
        entries={[]}
        granted={['*']}
        isLoading={false}
        error={new ApiError({ status: 503, message: 'permission catalog unavailable' })}
        onRetry={retry}
        isSaving={false}
        saveError={null}
        onSave={(codes) => saved.push(codes)}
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
