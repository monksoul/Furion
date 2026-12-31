'use client';

import { useEffect, useState } from 'react';
import { useTranslations } from 'next-intl';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/HStack';
import { Selector } from '@astryxdesign/core/Selector';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { VStack } from '@astryxdesign/core/VStack';
import { AppDialog } from '@/components/common/AppDialog';
import { ScriptSaveError } from '@/components/runtime/scripts/ScriptSaveError';
import type { FrontendScriptItem, FrontendScriptPlacement } from '@/lib/api/schemas';
import type { PluginApp } from '@/lib/apps';
import {
  MAX_FRONTEND_SCRIPT_CONTENT_LENGTH,
  MAX_FRONTEND_SCRIPT_TITLE_LENGTH,
  MAX_FRONTEND_SCRIPTS_TOTAL_LENGTH,
} from '@/lib/constants';
import { frontendScriptItemIssue, frontendScriptTitleIssue } from '@/lib/frontend-scripts';

/** 脚本编辑对话框属性 */
export interface ScriptEditorDialogProps {
  /** 对话框是否打开 */
  isOpen: boolean;
  /** 是否添加新脚本 */
  isCreate: boolean;
  /** 编辑中的脚本 */
  item: FrontendScriptItem | null;
  /** 脚本序号 */
  position: number;
  /** 可用插件应用 */
  apps: readonly PluginApp[];
  /** 是否只读 */
  readOnly: boolean;
  /** 其他脚本已占字符数 */
  otherTotalChars: number;
  /** 是否正在保存 */
  isSaving: boolean;
  /** 保存失败原因 */
  error: unknown;
  /** 提交脚本 */
  onSubmit: (item: FrontendScriptItem) => void;
  /** 开关状态回调 */
  onOpenChange: (open: boolean) => void;
}

/** 脚本编辑对话框 */
export function ScriptEditorDialog({
  isOpen,
  isCreate,
  item,
  position,
  apps,
  readOnly,
  otherTotalChars,
  isSaving,
  error,
  onSubmit,
  onOpenChange,
}: ScriptEditorDialogProps) {
  const t = useTranslations('runtime.scripts');
  const common = useTranslations('common');
  const [fields, setFields] = useState({
    title: '',
    targetPluginId: '',
    placement: 'head' as FrontendScriptPlacement,
    content: '',
  });
  const [contentTouched, setContentTouched] = useState(false);
  const { title, targetPluginId, placement, content } = fields;

  useEffect(() => {
    if (!isOpen) return;
    setFields({
      title: item?.title ?? '',
      targetPluginId: item?.targetPluginId ?? '',
      placement: item?.placement ?? 'head',
      content: item?.content ?? '',
    });
    setContentTouched(false);
  }, [isOpen, item]);

  const draft: FrontendScriptItem = {
    title: title.length === 0 ? null : title,
    targetPluginId: targetPluginId.length === 0 ? null : targetPluginId,
    placement,
    content,
  };
  const contentIssue = frontendScriptItemIssue(draft);
  const titleIssue = frontendScriptTitleIssue(draft);
  const projectedTotal = otherTotalChars + content.length;
  const overTotal = projectedTotal > MAX_FRONTEND_SCRIPTS_TOTAL_LENGTH;
  const contentMessage =
    contentIssue === 'empty'
      ? t('emptyContent')
      : contentIssue === 'tooLong'
        ? t('contentTooLong', { limit: MAX_FRONTEND_SCRIPT_CONTENT_LENGTH })
        : overTotal
          ? t('totalTooLong', { limit: MAX_FRONTEND_SCRIPTS_TOTAL_LENGTH })
          : undefined;
  const showContentMessage = contentIssue === 'tooLong' || overTotal || contentTouched;
  const invalid = contentIssue !== null || titleIssue !== null || overTotal;
  const canSave = !readOnly && !invalid && !isSaving;

  const dialogTitle = isCreate ? t('createTitle') : readOnly ? t('viewTitle') : t('editTitle');
  const targetOptions = [
    { value: '', label: t('targetGlobal') },
    ...apps.map((app) => ({ value: app.pluginId, label: app.name })),
    ...(targetPluginId.length > 0 && !apps.some((app) => app.pluginId === targetPluginId)
      ? [{ value: targetPluginId, label: targetPluginId }]
      : []),
  ];
  const placementOptions = [
    { value: 'head', label: t('placementHead') },
    { value: 'body', label: t('placementBody') },
  ];

  const submit = (): void => {
    setContentTouched(true);
    if (!canSave) return;
    const trimmedTitle = title.trim();
    onSubmit({
      title: trimmedTitle.length === 0 ? null : trimmedTitle,
      targetPluginId: targetPluginId.length === 0 ? null : targetPluginId,
      placement,
      content,
    });
  };

  return (
    <AppDialog
      isOpen={isOpen}
      onOpenChange={onOpenChange}
      title={dialogTitle}
      subtitle={t('itemTitle', { index: position })}
      size="form"
      footer={
        readOnly ? undefined : (
          <HStack gap={2} justify="end" wrap="wrap">
            <Button
              label={common('cancel')}
              variant="secondary"
              isDisabled={isSaving}
              onClick={() => onOpenChange(false)}
            />
            <Button
              label={common('save')}
              variant="primary"
              isLoading={isSaving}
              isDisabled={isSaving}
              onClick={submit}
            />
          </HStack>
        )
      }
    >
      <VStack gap={4} width="100%">
        {error !== null ? <ScriptSaveError error={error} /> : null}
        <TextInput
          label={t('titleLabel')}
          description={t('titleHint')}
          placeholder={t('titlePlaceholder')}
          value={title}
          onChange={(next) => setFields((current) => ({ ...current, title: next }))}
          isOptional
          isReadOnly={readOnly}
          width="100%"
          status={
            titleIssue === null
              ? undefined
              : { type: 'error', message: t('titleTooLong', { limit: MAX_FRONTEND_SCRIPT_TITLE_LENGTH }) }
          }
        />
        <Selector
          label={t('targetLabel')}
          options={targetOptions}
          value={targetPluginId}
          onChange={(value: string | null) => setFields((current) => ({ ...current, targetPluginId: value ?? '' }))}
          isDisabled={readOnly}
          width="100%"
        />
        <VStack gap={1} width="100%">
          <Selector
            label={t('placementLabel')}
            options={placementOptions}
            value={placement}
            onChange={(value: string | null) => {
              if (value === 'head' || value === 'body') setFields((current) => ({ ...current, placement: value }));
            }}
            isDisabled={readOnly}
            width="100%"
          />
          <Text type="supporting" color="secondary">
            {t('placementHint')}
          </Text>
        </VStack>
        <VStack gap={1} width="100%">
          <TextArea
            label={t('contentLabel')}
            description={t('contentHint')}
            placeholder={t('contentPlaceholder')}
            value={content}
            onChange={(next) => setFields((current) => ({ ...current, content: next }))}
            onBlur={() => setContentTouched(true)}
            rows={8}
            hasSpellCheck={false}
            isReadOnly={readOnly}
            width="100%"
            status={
              showContentMessage && contentMessage !== undefined
                ? { type: 'error', message: contentMessage }
                : undefined
            }
          />
          <Text type="supporting" color="secondary">
            {t('charCount', { count: content.length, limit: MAX_FRONTEND_SCRIPT_CONTENT_LENGTH })}
          </Text>
        </VStack>
      </VStack>
    </AppDialog>
  );
}
