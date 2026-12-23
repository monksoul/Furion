'use client';

import { useEffect, useState } from 'react';
import { useTranslations } from 'next-intl';
import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { HStack } from '@astryxdesign/core/HStack';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { AppDialog } from '@/components/common/AppDialog';
import { ErrorState } from '@/components/common/ErrorState';
import { LoadingSection } from '@/components/common/LoadingSection';

/** 一个可选项 */
export interface AccessSelectionOption {
  /** 选项标识 */
  id: string;
  /** 选项显示名 */
  label: string;
  /** 选项补充文字 */
  description?: string;
}

/** 多选对话框属性 */
export interface AccessSelectionDialogProps {
  /** 是否打开 */
  isOpen: boolean;
  /** 打开状态变化回调 */
  onOpenChange: (open: boolean) => void;
  /** 标题 */
  title: string;
  /** 全部可选项 */
  options: AccessSelectionOption[];
  /** 已选标识 */
  selected: string[];
  /** 读取中 */
  isLoading: boolean;
  /** 读取错误 */
  error: unknown;
  /** 保存中 */
  isSaving: boolean;
  /** 保存错误 */
  saveError: unknown;
  /** 保存回调 */
  onSave: (ids: string[]) => void;
}

/** 多选对话框 */
export function AccessSelectionDialog({
  isOpen,
  onOpenChange,
  title,
  options,
  selected,
  isLoading,
  error,
  isSaving,
  saveError,
  onSave,
}: AccessSelectionDialogProps) {
  const common = useTranslations('common');
  const [draft, setDraft] = useState<string[]>(selected);

  useEffect(() => {
    setDraft(selected);
  }, [selected, isOpen]);

  const toggle = (id: string, checked: boolean): void => {
    setDraft((current) => (checked ? [...current, id] : current.filter((item) => item !== id)));
  };

  return (
    <AppDialog
      isOpen={isOpen}
      onOpenChange={onOpenChange}
      title={title}
      footer={
        <HStack gap={2} justify="end">
          <Button label={common('cancel')} variant="secondary" onClick={() => onOpenChange(false)} />
          <Button
            label={common('save')}
            variant="primary"
            isLoading={isSaving}
            isDisabled={isSaving || isLoading}
            onClick={() => onSave(draft)}
          />
        </HStack>
      }
    >
      <VStack gap={3} width="100%">
        {isLoading ? <LoadingSection /> : null}
        {!isLoading && error !== undefined && error !== null ? <ErrorState error={error} compact /> : null}
        {!isLoading && (error === undefined || error === null) && options.length === 0 ? (
          <Text type="supporting" color="secondary">
            {common('noItems')}
          </Text>
        ) : null}
        {!isLoading && (error === undefined || error === null)
          ? options.map((option) => (
              <CheckboxInput
                key={option.id}
                label={option.label}
                description={option.description}
                value={draft.includes(option.id)}
                isDisabled={isSaving}
                onChange={(checked) => toggle(option.id, checked)}
              />
            ))
          : null}
        {saveError !== undefined && saveError !== null ? <ErrorState error={saveError} compact /> : null}
      </VStack>
    </AppDialog>
  );
}
