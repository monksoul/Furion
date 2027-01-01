'use client';

import { useEffect, useState } from 'react';
import { useTranslations } from 'next-intl';
import { Banner } from '@astryxdesign/core/Banner';
import { Braces } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { Code } from '@astryxdesign/core/Code';
import { HStack } from '@astryxdesign/core/HStack';
import { Text } from '@astryxdesign/core/Text';
import { Icon } from '@astryxdesign/core/Icon';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useToast } from '@astryxdesign/core/Toast';
import { VStack } from '@astryxdesign/core/VStack';
import { AppDialog } from '@/components/common/AppDialog';
import { ConfirmDialog } from '@/components/common/ConfirmDialog';
import { ErrorState } from '@/components/common/ErrorState';
import { LoadingSection } from '@/components/common/LoadingSection';
import { usePluginConfiguration, usePluginConfigurationMutation } from '@/lib/api/hooks';
import { useRefreshAfterWrite } from '@/hooks/use-refresh-after-write';
import { MAX_PLUGIN_CONFIGURATION_DEPTH, MAX_PLUGIN_CONFIGURATION_LENGTH } from '@/lib/constants';
import { ApiError } from '@/lib/errors';
import { useSession } from '@/stores/session';

/** 文档校验结果 */
type DocumentIssue = 'invalid' | 'notObject' | 'tooLarge' | 'tooDeep' | 'invalidKey';

/** 校验属性名是否含控制字符 */
function hasControlCharacter(value: string): boolean {
  for (let index = 0; index < value.length; index += 1) {
    const code = value.charCodeAt(index);
    if (code <= 0x1f || (code >= 0x7f && code <= 0x9f)) return true;
  }
  return false;
}

/** 插件配置对话框属性 */
export interface PluginConfigurationDialogProps {
  /** 打开的插件标识 */
  pluginId: string | null;
  /** 打开状态变化回调 */
  onOpenChange: (open: boolean) => void;
}

/** 校验配置值的嵌套深度与属性名 */
function inspectValue(value: unknown, depth: number): DocumentIssue | null {
  if (depth > MAX_PLUGIN_CONFIGURATION_DEPTH) return 'tooDeep';
  if (Array.isArray(value)) {
    for (const item of value) {
      const issue = inspectValue(item, depth + 1);
      if (issue !== null) return issue;
    }
    return null;
  }
  if (value !== null && typeof value === 'object') {
    for (const [key, child] of Object.entries(value as Record<string, unknown>)) {
      if (key.trim().length === 0 || key.includes(':') || hasControlCharacter(key)) return 'invalidKey';
      const issue = inspectValue(child, depth + 1);
      if (issue !== null) return issue;
    }
  }
  return null;
}

/** 校验配置文档 */
function inspectDocument(text: string): DocumentIssue | null {
  if (text.length > MAX_PLUGIN_CONFIGURATION_LENGTH) return 'tooLarge';
  let parsed: unknown;
  try {
    parsed = JSON.parse(text);
  } catch {
    return 'invalid';
  }
  if (parsed === null || typeof parsed !== 'object' || Array.isArray(parsed)) return 'notObject';
  return inspectValue(parsed, 0);
}

/** 校验结果的提示文案 */
function issueMessageKey(issue: DocumentIssue): string {
  switch (issue) {
    case 'invalid':
      return 'invalidJson';
    case 'notObject':
      return 'notObject';
    case 'tooLarge':
      return 'tooLarge';
    case 'tooDeep':
      return 'tooDeep';
    default:
      return 'invalidKey';
  }
}

/** 把 JSON 文档排成缩进格式 */
function formatDocument(text: string): string {
  try {
    const parsed: unknown = JSON.parse(text);
    if (parsed === null || typeof parsed !== 'object' || Array.isArray(parsed)) return text;
    return JSON.stringify(parsed, null, 2);
  } catch {
    return text;
  }
}

/** 插件配置对话框 */
export function PluginConfigurationDialog({ pluginId, onOpenChange }: PluginConfigurationDialogProps) {
  const t = useTranslations('plugins.configuration');
  const runtime = useTranslations('runtime');
  const common = useTranslations('common');
  const toast = useToast();
  const refreshAfterWrite = useRefreshAfterWrite();
  const canManage = useSession((state) => state.account?.capabilities.settingsManage === true);
  const configuration = usePluginConfiguration(pluginId);
  const mutation = usePluginConfigurationMutation();
  const [draft, setDraft] = useState('');
  const [baseline, setBaseline] = useState('');
  const [writeError, setWriteError] = useState<unknown>(null);
  const [discardOpen, setDiscardOpen] = useState(false);
  const [saving, setSaving] = useState(false);
  const payload =
    configuration.data !== undefined && configuration.data.pluginId === pluginId ? configuration.data : undefined;
  const payloadJson = payload?.json ?? null;

  useEffect(() => {
    if (payloadJson === null) return;
    setDraft(payloadJson);
    setBaseline(payloadJson);
    setWriteError(null);
  }, [payloadJson]);

  const issue = inspectDocument(draft);
  const dirty = draft !== baseline;
  const submitting = mutation.isMutating || saving;
  const notApplied =
    writeError instanceof ApiError && (writeError.status === 503 || writeError.code === 'configuration.unavailable');
  const storageLabel =
    payload?.storage === 'file'
      ? runtime('storageFile')
      : payload?.storage === 'memory'
        ? runtime('storageMemory')
        : null;
  const issueMessage =
    issue === null
      ? undefined
      : issue === 'tooDeep'
        ? t('tooDeep', { limit: MAX_PLUGIN_CONFIGURATION_DEPTH })
        : t(issueMessageKey(issue));

  const requestClose = (): void => {
    if (submitting) return;
    if (dirty) {
      setDiscardOpen(true);
      return;
    }
    onOpenChange(false);
  };

  const submit = async (): Promise<void> => {
    if (pluginId === null || issue !== null || submitting) return;
    setWriteError(null);
    setSaving(true);
    try {
      const result = await mutation.trigger({ pluginId, json: draft });
      toast({
        type: 'info',
        uniqueID: 'plugin-configuration-write',
        body: (
          <VStack gap={0.5}>
            <Text type="body" weight="semibold">
              {result.changed ? t('saved') : t('unchanged')}
            </Text>
            {storageLabel !== null ? <Text type="supporting">{storageLabel}</Text> : null}
          </VStack>
        ),
      });
      await refreshAfterWrite(() => configuration.mutate());
    } catch (error) {
      setWriteError(error);
      return;
    } finally {
      setSaving(false);
    }
    onOpenChange(false);
  };

  return (
    <>
      <AppDialog
        isOpen={pluginId !== null && !discardOpen}
        onOpenChange={(open) => {
          if (!open) requestClose();
        }}
        title={t('title')}
        subtitle={pluginId ?? undefined}
        size="form"
        footer={
          <HStack gap={2} justify="between" wrap="wrap" width="100%">
            <Button
              label={t('format')}
              variant="ghost"
              icon={<Icon icon={Braces} size="sm" />}
              isDisabled={!canManage || payload === undefined || issue !== null || !dirty || submitting}
              onClick={() => setDraft(formatDocument(draft))}
            />
            <HStack gap={2} vAlign="center" wrap="wrap">
              <Button label={common('cancel')} variant="secondary" isDisabled={submitting} onClick={requestClose} />
              <Button
                label={t('save')}
                variant="primary"
                isLoading={submitting}
                isDisabled={!canManage || payload === undefined || issue !== null || !dirty || submitting}
                onClick={() => void submit()}
              />
            </HStack>
          </HStack>
        }
      >
        <VStack gap={3} width="100%">
          <Text type="supporting" color="secondary">
            {t('description')}
          </Text>
          {payload === undefined ? (
            configuration.error !== undefined ? (
              <ErrorState error={configuration.error} onRetry={() => void configuration.mutate()} compact />
            ) : (
              <LoadingSection rows={6} compact />
            )
          ) : (
            <>
              <HStack gap={2} vAlign="center" wrap="wrap">
                <Code>{'Furion:Plugins:' + pluginId}</Code>
              </HStack>
              {payload.storage === 'memory' ? (
                <Banner
                  status="warning"
                  title={runtime('storageMemory')}
                  description={t('memoryStorageHint')}
                  collapsible={false}
                />
              ) : null}
              {payload.secretKeys.length > 0 ? (
                <Text type="supporting" color="secondary">
                  {t('secretHint', { keys: payload.secretKeys.join(', ') })}
                </Text>
              ) : null}
              {canManage ? null : (
                <Text type="supporting" color="secondary">
                  {t('manageForbiddenHint')}
                </Text>
              )}
              <TextArea
                label={t('editorLabel')}
                description={t('editorHint')}
                value={draft}
                onChange={(value) => {
                  if (!submitting) setDraft(value);
                }}
                rows={16}
                hasSpellCheck={false}
                width="100%"
                isReadOnly={!canManage || submitting}
                status={issueMessage === undefined ? undefined : { type: 'error', message: issueMessage }}
              />
              {writeError !== null ? (
                notApplied ? (
                  <Banner
                    role="alert"
                    status="error"
                    title={runtime('writeNotApplied')}
                    description={runtime('writeNotAppliedDescription')}
                    collapsible={false}
                  />
                ) : (
                  <ErrorState error={writeError} compact />
                )
              ) : null}
            </>
          )}
        </VStack>
      </AppDialog>
      <ConfirmDialog
        isOpen={discardOpen}
        onOpenChange={(open) => {
          if (!open) setDiscardOpen(false);
        }}
        title={runtime('dirtyLeave')}
        description={t('dirtyLeaveDescription')}
        actionLabel={common('confirm')}
        tone="danger"
        onAction={() => {
          setDiscardOpen(false);
          onOpenChange(false);
        }}
      />
    </>
  );
}
