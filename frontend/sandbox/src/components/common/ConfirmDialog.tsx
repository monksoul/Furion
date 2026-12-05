'use client';

import { useEffect, useState, type ReactNode } from 'react';
import { useTranslations } from 'next-intl';
import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Banner } from '@astryxdesign/core/Banner';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/HStack';
import { VStack } from '@astryxdesign/core/VStack';
import { AppDialog } from '@/components/common/AppDialog';
import { DIALOG_WIDTH } from '@/lib/dialog';

/** 确认语气 */
export type ConfirmTone = 'danger' | 'primary';

/** 确认框属性 */
export interface ConfirmDialogProps {
  /** 是否打开 */
  isOpen: boolean;
  /** 打开状态变化回调 */
  onOpenChange: (open: boolean) => void;
  /** 标题 */
  title: string;
  /** 描述 */
  description: string;
  /** 主按钮文案 */
  actionLabel: string;
  /** 确认后的执行函数 */
  onAction: () => unknown;
  /** 主按钮加载中 */
  isActionLoading?: boolean;
  /** 取消按钮文案 */
  cancelLabel?: string;
  /** 按钮样式 */
  tone?: ConfirmTone;
  /** 要求逐字输入的目标文本 */
  requireMatch?: string;
  /** 描述下方的附加表单内容 */
  extraContent?: ReactNode;
}

/** 统一确认框 */
export function ConfirmDialog({
  isOpen,
  onOpenChange,
  title,
  description,
  actionLabel,
  onAction,
  isActionLoading = false,
  cancelLabel,
  tone = 'primary',
  requireMatch,
  extraContent,
}: ConfirmDialogProps) {
  const t = useTranslations('common');

  if (requireMatch === undefined && extraContent === undefined) {
    return (
      <AlertDialog
        isOpen={isOpen}
        width={DIALOG_WIDTH.confirm}
        onOpenChange={onOpenChange}
        title={title}
        description={description}
        actionLabel={actionLabel}
        cancelLabel={cancelLabel ?? t('cancel')}
        actionVariant={tone === 'danger' ? 'destructive' : 'primary'}
        isActionLoading={isActionLoading}
        onAction={onAction}
      />
    );
  }

  if (requireMatch === undefined) {
    return (
      <AppDialog
        isOpen={isOpen}
        onOpenChange={onOpenChange}
        title={title}
        subtitle={description}
        size="confirm"
        footer={
          <HStack gap={2} justify="end" wrap="wrap">
            <Button label={cancelLabel ?? t('cancel')} variant="secondary" onClick={() => onOpenChange(false)} />
            <Button
              label={actionLabel}
              variant={tone === 'danger' ? 'destructive' : 'primary'}
              isLoading={isActionLoading}
              onClick={() => void onAction()}
            />
          </HStack>
        }
      >
        {extraContent}
      </AppDialog>
    );
  }
  return (
    <SystemConfirmDialog
      isOpen={isOpen}
      onOpenChange={onOpenChange}
      title={title}
      description={description}
      actionLabel={actionLabel}
      onAction={onAction}
      isActionLoading={isActionLoading}
      cancelLabel={cancelLabel ?? t('cancel')}
      tone={tone}
      requireMatch={requireMatch}
      extraContent={extraContent}
    />
  );
}

/** 系统插件高风险操作确认框 */
function SystemConfirmDialog({
  isOpen,
  onOpenChange,
  title,
  description,
  actionLabel,
  onAction,
  isActionLoading,
  cancelLabel,
  tone,
  requireMatch,
  extraContent,
}: Required<
  Pick<
    ConfirmDialogProps,
    | 'isOpen'
    | 'onOpenChange'
    | 'title'
    | 'description'
    | 'actionLabel'
    | 'onAction'
    | 'cancelLabel'
    | 'tone'
    | 'requireMatch'
  >
> &
  Pick<ConfirmDialogProps, 'isActionLoading' | 'extraContent'>) {
  const t = useTranslations('common');
  const [value, setValue] = useState('');
  const matches = value === requireMatch;
  const descriptionText = t('systemConfirmDescription', { pluginId: requireMatch });
  const pluginIndex = descriptionText.indexOf(requireMatch);

  useEffect(() => {
    if (!isOpen) setValue('');
  }, [isOpen]);

  return (
    <AppDialog
      isOpen={isOpen}
      onOpenChange={onOpenChange}
      title={title}
      subtitle={description}
      size="confirm"
      footer={
        <HStack gap={2} justify="end" wrap="wrap">
          <Button label={cancelLabel} variant="secondary" onClick={() => onOpenChange(false)} />
          <Button
            label={actionLabel}
            variant={tone === 'danger' ? 'destructive' : 'primary'}
            isDisabled={!matches}
            isLoading={isActionLoading}
            onClick={() => {
              if (matches) void onAction();
            }}
          />
        </HStack>
      }
    >
      <VStack gap={3}>
        <Banner
          status="warning"
          title={t('systemConfirmTitle')}
          description={
            pluginIndex < 0 ? (
              descriptionText
            ) : (
              <Text type="inherit">
                {descriptionText.slice(0, pluginIndex)}
                <u>{requireMatch}</u>
                {descriptionText.slice(pluginIndex + requireMatch.length)}
              </Text>
            )
          }
        />
        {extraContent}
        <TextInput
          label={t('typeToConfirm')}
          placeholder={requireMatch}
          value={value}
          onChange={setValue}
          hasAutoFocus
          autoComplete="off"
          onKeyDown={(event) => {
            if (event.key !== 'Enter' || !matches) return;
            event.preventDefault();
            void onAction();
          }}
        />
      </VStack>
    </AppDialog>
  );
}
