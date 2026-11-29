'use client';

import { useEffect, useState, type ReactNode } from 'react';
import { useTranslations } from 'next-intl';
import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Banner } from '@astryxdesign/core/Banner';
import { TextInput } from '@astryxdesign/core/TextInput';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/HStack';
import { VStack } from '@astryxdesign/core/VStack';
import { AppDialog } from '@/components/common/AppDialog';
import { DIALOG_WIDTH } from '@/lib/dialog';

/** 确认语气：危险操作（卸载、重启宿主、撤销信任）用 danger，其余用 primary。 */
export type ConfirmTone = 'danger' | 'primary';

/** 确认框属性。 */
export interface ConfirmDialogProps {
  /** 是否打开。 */
  isOpen: boolean;
  /** 打开状态变化回调。 */
  onOpenChange: (open: boolean) => void;
  /** 标题，写明要执行的动作。 */
  title: string;
  /** 说明，必须写清后果。 */
  description: string;
  /** 主按钮文案，写明具体动作。 */
  actionLabel: string;
  /** 确认后的执行函数。 */
  onAction: () => unknown;
  /** 主按钮加载中，默认 false。 */
  isActionLoading?: boolean;
  /** 取消按钮文案，默认取通用取消。 */
  cancelLabel?: string;
  /** 决策语气，默认 primary；只有不可逆或高影响操作才用 danger。 */
  tone?: ConfirmTone;
  /** 要求逐字输入的目标文本；设置后必须输入完全匹配才允许执行。 */
  requireMatch?: string;
  /** 描述下方的附加表单内容，例如卸载时的删除数据开关。 */
  extraContent?: ReactNode;
}

/** 统一确认框；按钮文案写明具体动作，语气按操作影响分级。 */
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
  extraContent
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
        // AlertDialog 自带英文取消文案，控制台统一用本站文案。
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
        footer={(
          <HStack gap={2} justify="end" wrap="wrap">
            <Button label={cancelLabel ?? t('cancel')} variant="secondary" onClick={() => onOpenChange(false)} />
            <Button
              label={actionLabel}
              variant={tone === 'danger' ? 'destructive' : 'primary'}
              isLoading={isActionLoading}
              onClick={() => void onAction()}
            />
          </HStack>
        )}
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

/**
 * 系统插件高影响操作确认
 *
 * 必须逐字输入插件标识才可执行，其余确认框不要求输入。
 * 输入框回车即执行主动作，与全站单行表单一致。
 */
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
  extraContent
}: Required<Pick<ConfirmDialogProps, 'isOpen' | 'onOpenChange' | 'title' | 'description' | 'actionLabel' | 'onAction' | 'cancelLabel' | 'tone' | 'requireMatch'>> & Pick<ConfirmDialogProps, 'isActionLoading' | 'extraContent'>) {
  const t = useTranslations('common');
  const [value, setValue] = useState('');
  const matches = value === requireMatch;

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
      footer={(
        <HStack gap={2} justify="end" wrap="wrap">
          <Button label={cancelLabel} variant="secondary" onClick={() => onOpenChange(false)} />
          <Button
            label={actionLabel}
            variant={tone === 'danger' ? 'destructive' : 'primary'}
            isDisabled={!matches}
            isLoading={isActionLoading}
            onClick={() => { if (matches) void onAction(); }}
          />
        </HStack>
      )}
    >
      <VStack gap={3}>
        <Banner status="warning" title={t('systemConfirmTitle')} description={t('systemConfirmDescription', { pluginId: requireMatch })} />
        {extraContent}
        <TextInput
          label={t('typeToConfirm')}
          placeholder={requireMatch}
          value={value}
          onChange={setValue}
          hasAutoFocus
          autoComplete="off"
          onKeyDown={(event) => {
            // 单行输入框回车即执行主动作，与全站其他单行表单一致。
            if (event.key !== 'Enter' || !matches) return;
            event.preventDefault();
            void onAction();
          }}
        />
      </VStack>
    </AppDialog>
  );
}
