'use client';

import { useEffect, useState } from 'react';
import { useTranslations } from 'next-intl';
import { FolderPlus, Plus } from 'lucide-react';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useToast } from '@astryxdesign/core/Toast';
import { VStack } from '@astryxdesign/core/VStack';
import { useAddFeedSourceMutation, useRemoveFeedSourceMutation, useUpdateFeedSourceMutation } from '@/lib/api/hooks';
import { useDesktop } from '@/lib/media';
import { useRefreshAfterWrite } from '@/hooks/use-refresh-after-write';
import type { FeedSource } from '@/lib/api/schemas';
import { AppDialog } from '@/components/common/AppDialog';
import { ConfirmDialog } from '@/components/common/ConfirmDialog';
import { ErrorState } from '@/components/common/ErrorState';
import { FeedSourcesList, FeedSourcesTable } from '@/components/plugins/FeedSourceTables';

/** 源管理对话框属性 */
export interface FeedSourceManagerDialogProps {
  /** 是否打开 */
  isOpen: boolean;
  /** 全部源 */
  sources: FeedSource[];
  /** 能否管理源 */
  canManage: boolean;
  /** 打开状态变化回调 */
  onOpenChange: (open: boolean) => void;
  /** 源变更后的刷新回调 */
  onChanged: () => Promise<void>;
}

/** 源表单状态 */
interface FeedSourceFormValues {
  /** 显示名称 */
  name: string;
  /** 索引地址或本地目录 */
  location: string;
  /** 是否参与搜索 */
  enabled: boolean;
}

/** 表单目标 */
interface FeedSourceFormTarget {
  /** 编辑的源，空为新建 */
  source: FeedSource | null;
}

/** 源管理对话框 */
export function FeedSourceManagerDialog({
  isOpen,
  sources,
  canManage,
  onOpenChange,
  onChanged,
}: FeedSourceManagerDialogProps) {
  const t = useTranslations('plugins.sources');
  const common = useTranslations('common');
  const desktop = useDesktop();
  const toast = useToast();
  const refreshAfterWrite = useRefreshAfterWrite();
  const add = useAddFeedSourceMutation();
  const update = useUpdateFeedSourceMutation();
  const remove = useRemoveFeedSourceMutation();
  const [form, setForm] = useState<FeedSourceFormTarget | null>(null);
  const [values, setValues] = useState<FeedSourceFormValues>({ name: '', location: '', enabled: true });
  const [error, setError] = useState<unknown>(null);
  const [deleteTarget, setDeleteTarget] = useState<FeedSource | null>(null);
  const editing = form?.source ?? null;

  useEffect(() => {
    if (isOpen) return;
    setForm(null);
    setError(null);
    setDeleteTarget(null);
  }, [isOpen]);

  const pending = add.isMutating || update.isMutating;
  const canSave = values.name.trim().length > 0 && values.location.trim().length > 0;

  const openAdd = (): void => {
    setForm({ source: null });
    setValues({ name: '', location: '', enabled: true });
    setError(null);
  };

  const openEdit = (source: FeedSource): void => {
    setForm({ source });
    setValues({ name: source.name, location: source.location, enabled: source.enabled });
    setError(null);
  };

  const save = async (): Promise<void> => {
    setError(null);
    if (!canSave) return;
    try {
      if (editing === null) {
        await add.trigger({ name: values.name.trim(), location: values.location.trim(), enabled: values.enabled });
      } else {
        await update.trigger({
          id: editing.id,
          name: values.name.trim(),
          location: values.location.trim(),
          enabled: values.enabled,
        });
      }
    } catch (cause) {
      setError(cause);
      return;
    }
    toast({ body: editing === null ? t('added') : t('updated'), type: 'info', uniqueID: 'feed-source' });
    setForm(null);
    await refreshAfterWrite(onChanged);
  };

  const confirmDelete = async (): Promise<void> => {
    if (deleteTarget === null) return;
    setError(null);
    try {
      await remove.trigger({ id: deleteTarget.id });
    } catch (cause) {
      setDeleteTarget(null);
      setError(cause);
      return;
    }
    setDeleteTarget(null);
    await refreshAfterWrite(onChanged);
    toast({ body: t('deleted'), type: 'info', uniqueID: 'feed-source' });
  };

  const addButton = canManage ? (
    <Button label={t('add')} variant="primary" icon={<Icon icon={Plus} size="sm" />} onClick={openAdd} />
  ) : undefined;

  return (
    <>
      <AppDialog
        isOpen={isOpen && deleteTarget === null}
        onOpenChange={onOpenChange}
        title={form !== null ? (editing === null ? t('addTitle') : t('editTitle')) : t('manageTitle')}
        subtitle={form !== null ? undefined : t('manageSubtitle')}
        size="settings"
      >
        {form !== null ? (
          <VStack
            gap={3}
            as="form"
            onSubmit={(event) => {
              event.preventDefault();
              void save();
            }}
          >
            <TextInput
              label={t('nameLabel')}
              placeholder={t('namePlaceholder')}
              value={values.name}
              onChange={(name) => setValues((current) => ({ ...current, name }))}
              isRequired
              width="100%"
            />
            <TextInput
              label={t('locationLabel')}
              description={t('locationHint')}
              value={values.location}
              onChange={(location) => setValues((current) => ({ ...current, location }))}
              isRequired
              width="100%"
            />
            <CheckboxInput
              label={t('enabledLabel')}
              description={t('enabledHint')}
              value={values.enabled}
              onChange={(enabled) => setValues((current) => ({ ...current, enabled }))}
            />
            {error !== null ? <ErrorState error={error} compact /> : null}
            <HStack gap={2} justify="end">
              <Button
                label={common('cancel')}
                variant="secondary"
                onClick={() => {
                  setError(null);
                  setForm(null);
                }}
              />
              <Button
                type="submit"
                label={t('save')}
                variant="primary"
                isLoading={pending}
                isDisabled={pending || !canSave}
              />
            </HStack>
          </VStack>
        ) : (
          <VStack gap={3} width="100%">
            {sources.length > 0 ? (
              <HStack justify="between" vAlign="center" wrap="wrap" gap={2} width="100%">
                <Badge variant="neutral" label={t('sourceCount', { count: sources.length })} />
                {addButton}
              </HStack>
            ) : null}
            {error !== null ? <ErrorState error={error} compact /> : null}
            {sources.length === 0 ? (
              <EmptyState
                title={t('empty')}
                description={canManage ? t('emptyDescription') : t('emptyDescriptionReadOnly')}
                icon={<Icon icon={FolderPlus} size="lg" color="secondary" />}
                actions={addButton}
                isCompact
              />
            ) : desktop ? (
              <FeedSourcesTable sources={sources} canManage={canManage} onEdit={openEdit} onDelete={setDeleteTarget} />
            ) : (
              <FeedSourcesList sources={sources} canManage={canManage} onEdit={openEdit} onDelete={setDeleteTarget} />
            )}
          </VStack>
        )}
      </AppDialog>
      <ConfirmDialog
        isOpen={deleteTarget !== null}
        onOpenChange={(open) => {
          if (!open) setDeleteTarget(null);
        }}
        title={t('deleteTitle')}
        description={t('deleteDescription')}
        actionLabel={t('delete')}
        tone="danger"
        isActionLoading={remove.isMutating}
        onAction={confirmDelete}
      />
    </>
  );
}
