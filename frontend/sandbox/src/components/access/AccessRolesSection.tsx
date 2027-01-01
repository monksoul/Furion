'use client';

import { useEffect, useState } from 'react';
import { useTranslations } from 'next-intl';
import { Shield } from 'lucide-react';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { Section } from '@astryxdesign/core/Section';
import { Table, pixel } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { Token } from '@astryxdesign/core/Token';
import { VStack } from '@astryxdesign/core/VStack';
import { AccessPermissionsDialog } from '@/components/access/AccessPermissionsDialog';
import { AccessRoleDialog } from '@/components/access/AccessRoleDialog';
import { useAccessRolesActions } from '@/components/access/use-access-roles';
import { AsyncSection } from '@/components/common/AsyncSection';
import { ConfirmDialog } from '@/components/common/ConfirmDialog';
import { useAccessPermissions, useAccessRolePermissions, useAccessRoles } from '@/lib/api/hooks';
import type { AccessRole } from '@/lib/api/schemas';
import { useSession } from '@/stores/session';
import { useTableDensity } from '@/hooks/use-table-density';

/** 角色区当前打开的对话框 */
type RoleDialogState =
  | { kind: 'create' }
  | { kind: 'edit'; role: AccessRole }
  | { kind: 'permissions'; role: AccessRole }
  | { kind: 'delete'; role: AccessRole };

/** 角色区属性 */
export interface AccessRolesSectionProps {
  /** 提供方插件标识 */
  providerPluginId: string | null;
  /** 页头新建按钮的触发次数，大于 0 时打开新建对话框 */
  createTick: number;
}

/** 角色区 */
export function AccessRolesSection({ providerPluginId, createTick }: AccessRolesSectionProps) {
  const t = useTranslations('access');
  const common = useTranslations('common');
  const density = useTableDensity();
  const account = useSession((state) => state.account);
  const canManage = account?.capabilities.accessManage === true;
  const roles = useAccessRoles(true);
  const permissions = useAccessPermissions(true);
  const actions = useAccessRolesActions(async () => {
    await roles.mutate();
  });
  const [dialog, setDialog] = useState<RoleDialogState | null>(null);

  const granted = useAccessRolePermissions(dialog?.kind === 'permissions' ? dialog.role.id : null);
  const rows = roles.data ?? [];
  const clearSaveError = actions.clearSaveError;
  const permissionsLoading = permissions.isLoading || granted.isLoading;
  const permissionsError = permissions.error ?? granted.error;
  const permissionsRetrying = permissions.isValidating || granted.isValidating;
  const retryPermissions = (): void => {
    void permissions.mutate();
    if (dialog?.kind === 'permissions') void granted.mutate();
  };
  const openDialog = (next: RoleDialogState): void => {
    clearSaveError();
    setDialog(next);
  };
  const close = (open: boolean): void => {
    if (!open) {
      clearSaveError();
      setDialog(null);
    }
  };

  useEffect(() => {
    if (createTick > 0) {
      clearSaveError();
      setDialog({ kind: 'create' });
    }
  }, [createTick, clearSaveError]);

  return (
    <VStack gap={0} width="100%">
      <Section variant="transparent" padding={4}>
        <VStack gap={3}>
          <HStack gap={2} vAlign="center" wrap="wrap">
            <Text type="supporting" color="secondary">
              {t('rolesDescription', { provider: providerPluginId ?? '' })}
            </Text>
            {roles.data !== undefined ? <Badge variant="neutral" label={t('count', { count: rows.length })} /> : null}
          </HStack>
          <AsyncSection
            isLoading={roles.isLoading}
            isValidating={roles.isValidating}
            error={roles.error}
            hasData={roles.data !== undefined}
            isEmpty={rows.length === 0}
            onRetry={() => void roles.mutate()}
            empty={
              <EmptyState
                headingLevel={2}
                title={t('noRoles')}
                description={t('noRolesDescription')}
                icon={<Icon icon={Shield} size="lg" color="secondary" />}
              />
            }
          >
            <Table
              data={rows}
              density={density}
              hasHover
              textOverflow="truncate"
              columns={[
                {
                  key: 'name',
                  header: t('roleName'),
                  renderCell: (row) => (
                    <HStack gap={2} vAlign="center">
                      <Text type="body">{row.name}</Text>
                      {row.isProtected ? <Token size="sm" label={t('protected')} /> : null}
                    </HStack>
                  ),
                },
                {
                  key: 'description',
                  header: t('roleDescription'),
                  renderCell: (row) => (
                    <Text type="supporting" color="secondary">
                      {row.description ?? '—'}
                    </Text>
                  ),
                },
                {
                  key: 'userCount',
                  header: t('members'),
                  width: pixel(96),
                  renderCell: (row) => <Text type="body">{String(row.userCount)}</Text>,
                },
                {
                  key: 'permissionCount',
                  header: t('permissions'),
                  width: pixel(96),
                  renderCell: (row) => <Text type="body">{String(row.permissionCount)}</Text>,
                },
                {
                  key: 'actions',
                  header: common('actions'),
                  width: pixel(280),
                  renderCell: (row) =>
                    canManage ? (
                      <HStack gap={1} vAlign="center" wrap="nowrap">
                        <Button
                          label={common('edit')}
                          variant="ghost"
                          size="sm"
                          isDisabled={row.isProtected}
                          onClick={() => openDialog({ kind: 'edit', role: row })}
                        />
                        <Button
                          label={t('assignPermissions')}
                          variant="ghost"
                          size="sm"
                          onClick={() => openDialog({ kind: 'permissions', role: row })}
                        />
                        <Button
                          label={common('delete')}
                          variant="ghost"
                          size="sm"
                          isDisabled={row.isProtected}
                          onClick={() => openDialog({ kind: 'delete', role: row })}
                        />
                      </HStack>
                    ) : (
                      <Text type="supporting" color="secondary">
                        —
                      </Text>
                    ),
                },
              ]}
            />
          </AsyncSection>
        </VStack>
      </Section>
      <AccessRoleDialog
        isOpen={dialog?.kind === 'create' || dialog?.kind === 'edit'}
        onOpenChange={close}
        role={dialog?.kind === 'edit' ? dialog.role : null}
        isSaving={actions.isSaving}
        saveError={actions.saveError}
        onSave={(values) => {
          void actions.saveRole(values, dialog?.kind === 'edit' ? dialog.role : null).then((ok) => {
            if (ok) setDialog(null);
          });
        }}
      />
      <AccessPermissionsDialog
        isOpen={dialog?.kind === 'permissions'}
        onOpenChange={close}
        title={t('assignPermissionsFor', { name: dialog?.kind === 'permissions' ? dialog.role.name : '' })}
        isProtected={dialog?.kind === 'permissions' ? dialog.role.isProtected : false}
        entries={permissions.data ?? []}
        granted={granted.data ?? []}
        isLoading={permissionsLoading}
        error={permissionsError}
        onRetry={retryPermissions}
        isRetrying={permissionsRetrying}
        isSaving={actions.isSaving}
        saveError={actions.saveError}
        onSave={(codes) => {
          if (dialog?.kind !== 'permissions') return;
          void actions.savePermissions(dialog.role.id, codes).then((ok) => {
            if (ok) setDialog(null);
          });
        }}
      />
      <ConfirmDialog
        isOpen={dialog?.kind === 'delete'}
        onOpenChange={close}
        title={t('deleteRole')}
        description={t('deleteRoleDescription', { name: dialog?.kind === 'delete' ? dialog.role.name : '' })}
        actionLabel={common('delete')}
        tone="danger"
        isActionLoading={actions.isSaving}
        onAction={() => {
          if (dialog?.kind !== 'delete') return;
          void actions.removeRole(dialog.role.id).then((ok) => {
            if (ok) setDialog(null);
          });
        }}
      />
    </VStack>
  );
}
