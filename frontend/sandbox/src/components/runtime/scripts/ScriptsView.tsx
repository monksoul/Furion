'use client';

import { useEffect, useMemo, useState } from 'react';
import { useTranslations } from 'next-intl';
import { FileCode2 } from 'lucide-react';
import { Banner } from '@astryxdesign/core/Banner';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Icon } from '@astryxdesign/core/Icon';
import { Section } from '@astryxdesign/core/Section';
import { Text } from '@astryxdesign/core/Text';
import { useToast } from '@astryxdesign/core/Toast';
import { VStack } from '@astryxdesign/core/VStack';
import { AsyncSection } from '@/components/common/AsyncSection';
import { ConfirmDialog } from '@/components/common/ConfirmDialog';
import { LoadingSection } from '@/components/common/LoadingSection';
import { ScriptEditorDialog } from '@/components/runtime/scripts/ScriptEditorDialog';
import { ScriptSaveError } from '@/components/runtime/scripts/ScriptSaveError';
import { ScriptsList } from '@/components/runtime/scripts/ScriptsList';
import { usePluginApps } from '@/hooks/use-plugin-apps';
import { useRefreshAfterWrite } from '@/hooks/use-refresh-after-write';
import { useFrontendScripts, useFrontendScriptsMutation } from '@/lib/api/hooks';
import type { FrontendScriptItem } from '@/lib/api/schemas';
import { MAX_FRONTEND_SCRIPTS, MAX_FRONTEND_SCRIPTS_TOTAL_LENGTH } from '@/lib/constants';
import { frontendScriptListIssue, moveFrontendScript, normalizeFrontendScripts } from '@/lib/frontend-scripts';
import { useSession } from '@/stores/session';

/** 脚本注入视图属性 */
export interface ScriptsViewProps {
  /** 页头添加动作计数 */
  createTick: number;
}

/** 对话框目标 */
interface EditorTarget {
  /** 编辑的脚本下标 */
  index: number | null;
}

/** 运行时脚本注入视图 */
export function ScriptsView({ createTick }: ScriptsViewProps) {
  const t = useTranslations('runtime.scripts');
  const runtime = useTranslations('runtime');
  const toast = useToast();
  const refreshAfterWrite = useRefreshAfterWrite();
  const canManage = useSession((state) => state.account?.capabilities.settingsManage === true);
  const canViewPlugins = useSession((state) => state.account?.capabilities.pluginsView === true);
  const { apps } = usePluginApps(canViewPlugins);
  const response = useFrontendScripts(true);
  const mutation = useFrontendScriptsMutation();
  const [editor, setEditor] = useState<EditorTarget | null>(null);
  const [editorError, setEditorError] = useState<unknown>(null);
  const [removeIndex, setRemoveIndex] = useState<number | null>(null);
  const [commitError, setCommitError] = useState<unknown>(null);

  useEffect(() => {
    if (createTick <= 0) return;
    setEditorError(null);
    setEditor({ index: null });
  }, [createTick]);

  const items = useMemo<FrontendScriptItem[]>(
    () => (response.data === undefined ? [] : response.data.items),
    [response.data],
  );
  const totalChars = items.reduce((sum, item) => sum + item.content.length, 0);
  const listIssue = frontendScriptListIssue(items);
  const busy = mutation.isMutating;
  const editingIndex = editor === null ? null : editor.index;
  const editingItem = editingIndex === null ? null : (items[editingIndex] ?? null);

  const saveItems = async (next: readonly FrontendScriptItem[]): Promise<void> => {
    const result = await mutation.trigger({ items: normalizeFrontendScripts(next) });
    toast({
      type: 'info',
      uniqueID: 'frontend-scripts-write',
      body: result.changed ? t('saved') : t('unchanged'),
    });
    await refreshAfterWrite(() => response.mutate());
  };

  const openEditor = (index: number): void => {
    setEditorError(null);
    setEditor({ index });
  };

  const closeEditor = (open: boolean): void => {
    if (open) return;
    setEditor(null);
    setEditorError(null);
  };

  const submitEditor = async (item: FrontendScriptItem): Promise<void> => {
    const next =
      editingIndex === null
        ? [...items, item]
        : items.map((existing, index) => (index === editingIndex ? item : existing));
    setEditorError(null);
    try {
      await saveItems(next);
      setEditor(null);
    } catch (error) {
      setEditorError(error);
    }
  };

  const moveItem = async (index: number, delta: number): Promise<void> => {
    setCommitError(null);
    try {
      await saveItems(moveFrontendScript(items, index, delta));
    } catch (error) {
      setCommitError(error);
    }
  };

  const confirmRemove = async (): Promise<void> => {
    if (removeIndex === null) return;
    setCommitError(null);
    try {
      await saveItems(items.filter((_, index) => index !== removeIndex));
      setRemoveIndex(null);
    } catch (error) {
      setRemoveIndex(null);
      setCommitError(error);
    }
  };

  return (
    <VStack gap={0} width="100%">
      <Section variant="transparent" padding={4}>
        <VStack gap={3} width="100%">
          <Text type="supporting" color="secondary">
            {t('subtitle')}
          </Text>
          {canManage ? null : (
            <Text type="supporting" color="secondary">
              {runtime('manageForbiddenHint')}
            </Text>
          )}
          {listIssue !== null ? (
            <Banner
              role="alert"
              status="error"
              title={
                listIssue === 'tooMany'
                  ? t('tooMany', { limit: MAX_FRONTEND_SCRIPTS })
                  : t('totalTooLong', { limit: MAX_FRONTEND_SCRIPTS_TOTAL_LENGTH })
              }
              collapsible={false}
            />
          ) : null}
          {commitError !== null ? <ScriptSaveError error={commitError} /> : null}
          <AsyncSection
            isLoading={response.isLoading}
            isValidating={response.isValidating}
            error={response.error}
            hasData={response.data !== undefined}
            isEmpty={items.length === 0}
            onRetry={() => void response.mutate()}
            skeleton={<LoadingSection rows={4} compact />}
            empty={
              <EmptyState
                title={t('emptyTitle')}
                description={t('emptyDescription')}
                icon={<Icon icon={FileCode2} size="lg" color="secondary" />}
                isCompact
              />
            }
          >
            <ScriptsList
              items={items}
              apps={apps}
              canManage={canManage}
              isBusy={busy}
              onOpen={openEditor}
              onMove={(index, delta) => void moveItem(index, delta)}
              onRemove={(index) => {
                setCommitError(null);
                setRemoveIndex(index);
              }}
            />
          </AsyncSection>
        </VStack>
      </Section>
      <ScriptEditorDialog
        isOpen={editor !== null}
        isCreate={editor !== null && editor.index === null}
        item={editingItem}
        position={editingIndex === null ? items.length + 1 : editingIndex + 1}
        apps={apps}
        readOnly={!canManage}
        otherTotalChars={editingIndex === null ? totalChars : totalChars - (editingItem?.content.length ?? 0)}
        isSaving={busy}
        error={editorError}
        onSubmit={(item) => void submitEditor(item)}
        onOpenChange={closeEditor}
      />
      <ConfirmDialog
        isOpen={removeIndex !== null}
        onOpenChange={(open) => {
          if (!open) setRemoveIndex(null);
        }}
        title={t('removeTitle')}
        description={t('removeDescription')}
        actionLabel={t('remove')}
        tone="danger"
        isActionLoading={busy}
        onAction={() => void confirmRemove()}
      />
    </VStack>
  );
}
