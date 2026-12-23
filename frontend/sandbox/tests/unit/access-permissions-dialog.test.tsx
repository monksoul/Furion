import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { AccessPermissionsDialog } from '@/components/access/AccessPermissionsDialog';
import type { AccessPermission } from '@/lib/api/schemas';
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
});
