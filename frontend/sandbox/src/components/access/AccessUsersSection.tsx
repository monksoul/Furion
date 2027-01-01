'use client';

import { useEffect, useState } from 'react';
import { useTranslations } from 'next-intl';
import { UserRound } from 'lucide-react';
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
import { AccessPasswordDialog } from '@/components/access/AccessPasswordDialog';
import { AccessSelectionDialog } from '@/components/access/AccessSelectionDialog';
import { AccessUserDialog } from '@/components/access/AccessUserDialog';
import { useAccessUsersActions } from '@/components/access/use-access-users';
import { AsyncSection } from '@/components/common/AsyncSection';
import { ConfirmDialog } from '@/components/common/ConfirmDialog';
import { useAccessRoles, useAccessUserRoles, useAccessUsers } from '@/lib/api/hooks';
import type { AccessUser } from '@/lib/api/schemas';
import { useSession } from '@/stores/session';
import { useTableDensity } from '@/hooks/use-table-density';

/** 用户区当前打开的对话框 */
type UserDialogState =
  | { kind: 'create' }
  | { kind: 'edit'; user: AccessUser }
  | { kind: 'password'; user: AccessUser }
  | { kind: 'roles'; user: AccessUser }
  | { kind: 'delete'; user: AccessUser };

/** 用户区属性 */
export interface AccessUsersSectionProps {
  /** 提供方插件标识 */
  providerPluginId: string | null;
  /** 页头新建按钮的触发次数 */
  createTick: number;
}

/** 用户区 */
export function AccessUsersSection({ providerPluginId, createTick }: AccessUsersSectionProps) {
  const t = useTranslations('access');
  const common = useTranslations('common');
  const density = useTableDensity();
  const account = useSession((state) => state.account);
  const canManage = account?.capabilities.accessManage === true;
  const selfId = account?.user.id ?? null;
  const users = useAccessUsers(true);
  const roles = useAccessRoles(true);
  const actions = useAccessUsersActions(async () => {
    await users.mutate();
  });
  const [dialog, setDialog] = useState<UserDialogState | null>(null);

  const assignedRoles = useAccessUserRoles(dialog?.kind === 'roles' ? dialog.user.id : null);
  const rows = users.data ?? [];
  const clearSaveError = actions.clearSaveError;
  const rolesLoading = assignedRoles.isLoading || roles.isLoading;
  const rolesError = assignedRoles.error ?? roles.error;
  const rolesRetrying = assignedRoles.isValidating || roles.isValidating;
  const retryRoles = (): void => {
    void assignedRoles.mutate();
    void roles.mutate();
  };
  const openDialog = (next: UserDialogState): void => {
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
              {t('usersDescription', { provider: providerPluginId ?? '' })}
            </Text>
            {users.data !== undefined ? <Badge variant="neutral" label={t('count', { count: rows.length })} /> : null}
          </HStack>
          <AsyncSection
            isLoading={users.isLoading}
            isValidating={users.isValidating}
            error={users.error}
            hasData={users.data !== undefined}
            isEmpty={rows.length === 0}
            onRetry={() => void users.mutate()}
            empty={
              <EmptyState
                headingLevel={2}
                title={t('noUsers')}
                description={t('noUsersDescription')}
                icon={<Icon icon={UserRound} size="lg" color="secondary" />}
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
                  key: 'username',
                  header: t('username'),
                  renderCell: (row) => (
                    <HStack gap={2} vAlign="center">
                      <Text type="body">{row.username}</Text>
                      {row.isProtected ? <Token size="sm" label={t('protected')} /> : null}
                    </HStack>
                  ),
                },
                {
                  key: 'displayName',
                  header: t('displayName'),
                  renderCell: (row) => <Text type="body">{row.displayName}</Text>,
                },
                {
                  key: 'email',
                  header: t('email'),
                  renderCell: (row) => (
                    <Text type="supporting" color="secondary">
                      {row.email ?? '—'}
                    </Text>
                  ),
                },
                {
                  key: 'isEnabled',
                  header: t('status'),
                  width: pixel(96),
                  renderCell: (row) => <Token size="sm" label={row.isEnabled ? t('enabled') : t('disabled')} />,
                },
                {
                  key: 'actions',
                  header: common('actions'),
                  width: pixel(340),
                  renderCell: (row) =>
                    canManage ? (
                      <HStack gap={1} vAlign="center" wrap="nowrap">
                        <Button
                          label={common('edit')}
                          variant="ghost"
                          size="sm"
                          onClick={() => openDialog({ kind: 'edit', user: row })}
                        />
                        <Button
                          label={t('resetPassword')}
                          variant="ghost"
                          size="sm"
                          onClick={() => openDialog({ kind: 'password', user: row })}
                        />
                        <Button
                          label={t('assignRoles')}
                          variant="ghost"
                          size="sm"
                          onClick={() => openDialog({ kind: 'roles', user: row })}
                        />
                        <Button
                          label={common('delete')}
                          variant="ghost"
                          size="sm"
                          isDisabled={row.isProtected || row.id === selfId}
                          onClick={() => openDialog({ kind: 'delete', user: row })}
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
      <AccessUserDialog
        isOpen={dialog?.kind === 'create' || dialog?.kind === 'edit'}
        onOpenChange={close}
        user={dialog?.kind === 'edit' ? dialog.user : null}
        statusLockReason={
          dialog?.kind !== 'edit'
            ? null
            : dialog.user.id === selfId
              ? 'self'
              : dialog.user.isProtected
                ? 'protected'
                : null
        }
        isSaving={actions.isSaving}
        saveError={actions.saveError}
        onSave={(values) => {
          void actions.saveUser(values, dialog?.kind === 'edit' ? dialog.user : null).then((ok) => {
            if (ok) setDialog(null);
          });
        }}
      />
      <AccessPasswordDialog
        isOpen={dialog?.kind === 'password'}
        onOpenChange={close}
        username={dialog?.kind === 'password' ? dialog.user.username : ''}
        isSaving={actions.isSaving}
        saveError={actions.saveError}
        onSave={(password) => {
          if (dialog?.kind !== 'password') return;
          void actions.savePassword(dialog.user.id, password).then((ok) => {
            if (ok) setDialog(null);
          });
        }}
      />
      <AccessSelectionDialog
        isOpen={dialog?.kind === 'roles'}
        onOpenChange={close}
        title={t('assignRolesFor', { name: dialog?.kind === 'roles' ? dialog.user.username : '' })}
        options={(roles.data ?? []).map((role) => ({
          id: role.id,
          label: role.name,
          description: role.description ?? undefined,
        }))}
        selected={assignedRoles.data ?? []}
        isLoading={rolesLoading}
        error={rolesError}
        onRetry={retryRoles}
        isRetrying={rolesRetrying}
        isSaving={actions.isSaving}
        saveError={actions.saveError}
        onSave={(ids) => {
          if (dialog?.kind !== 'roles') return;
          void actions.saveRoles(dialog.user.id, ids).then((ok) => {
            if (ok) setDialog(null);
          });
        }}
      />
      <ConfirmDialog
        isOpen={dialog?.kind === 'delete'}
        onOpenChange={close}
        title={t('deleteUser')}
        description={t('deleteUserDescription', { username: dialog?.kind === 'delete' ? dialog.user.username : '' })}
        actionLabel={common('delete')}
        tone="danger"
        isActionLoading={actions.isSaving}
        onAction={() => {
          if (dialog?.kind !== 'delete') return;
          void actions.removeUser(dialog.user.id).then((ok) => {
            if (ok) setDialog(null);
          });
        }}
      />
    </VStack>
  );
}
