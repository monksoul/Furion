'use client';

import { useState } from 'react';
import { useForm, type UseFormReturn } from 'react-hook-form';
import { useTranslations } from 'next-intl';
import { VStack } from '@astryxdesign/core/VStack';
import { Text } from '@astryxdesign/core/Text';
import { useToast } from '@astryxdesign/core/Toast';
import { useSettingsMutation } from '@/lib/api/hooks';
import { ApiError } from '@/lib/errors';
import type { SettingsEntry } from '@/lib/api/schemas';

/** 写入表单取值 */
export interface WriteValues {
  /** 新值 */
  value: string;
  /** 是否移除该键 */
  remove: boolean;
  /** 是否把该键标记为机密 */
  isSecret: boolean;
}

/** 配置写入的选项 */
export interface ConfigWriteOptions {
  /** 服务端存储形态 */
  storage: string | undefined;
  /** 写入成功后的回读动作 */
  onWritten: () => Promise<unknown>;
}

/** 配置写入的状态与动作 */
export interface ConfigWriteState {
  /** 正在编辑的条目 */
  editing: SettingsEntry | null;
  /** 写入失败的错误 */
  error: unknown;
  /** 失败是否属于“改动未应用” */
  notApplied: boolean;
  /** 后端随失败给出的原文 */
  errorNote: string | null;
  /** 是否显示未保存离开确认 */
  discardOpen: boolean;
  /** 存储形态文案 */
  storageLabel: string | null;
  /** 是否正在提交 */
  isSubmitting: boolean;
  /** 勾选移除后输入框停用 */
  removeChecked: boolean;
  /** 是否允许把该键标记为机密 */
  canMarkSecret: boolean;
  /** 写入表单 */
  form: UseFormReturn<WriteValues>;
  /** 打开写入对话框并复位表单 */
  openEditor: (entry: SettingsEntry) => void;
  /** 请求关闭 */
  requestClose: () => void;
  /** 取消离开确认 */
  cancelDiscard: () => void;
  /** 确认放弃修改并关闭 */
  confirmDiscard: () => void;
  /** 提交写入 */
  submit: () => Promise<void>;
}

/** 是否为写入器不可用（503 或 configuration.unavailable） */
function isNotApplied(error: unknown): boolean {
  return error instanceof ApiError && (error.status === 503 || error.code === 'configuration.unavailable');
}

/** 运行时配置写入 */
export function useConfigWrite({ storage, onWritten }: ConfigWriteOptions): ConfigWriteState {
  const t = useTranslations('runtime');
  const common = useTranslations('common');
  const toast = useToast();
  const mutation = useSettingsMutation();
  const [editing, setEditing] = useState<SettingsEntry | null>(null);
  const [writeError, setWriteError] = useState<unknown>(null);
  const [notApplied, setNotApplied] = useState(false);
  const [discardOpen, setDiscardOpen] = useState(false);
  const form = useForm<WriteValues>({
    defaultValues: { value: '', remove: false, isSecret: false },
    mode: 'onSubmit',
  });
  const formDirty = form.formState.isDirty;
  const removeChecked = form.watch('remove');
  const canMarkSecret = editing !== null && !editing.isSecret;
  const storageLabel = storage === 'file' ? t('storageFile') : storage === 'memory' ? t('storageMemory') : null;

  const openEditor = (entry: SettingsEntry): void => {
    setEditing(entry);
    setWriteError(null);
    setNotApplied(false);
    form.reset({ value: '', remove: false, isSecret: false });
  };

  const requestClose = (): void => {
    if (formDirty) {
      setDiscardOpen(true);
      return;
    }
    setEditing(null);
  };

  const cancelDiscard = (): void => {
    setDiscardOpen(false);
  };

  const confirmDiscard = (): void => {
    setDiscardOpen(false);
    setEditing(null);
    form.reset({ value: '', remove: false, isSecret: false });
  };

  const submit = form.handleSubmit(async (values) => {
    if (editing === null) return;
    setWriteError(null);
    setNotApplied(false);
    if (!values.remove && values.value.length === 0) {
      toast({ type: 'info', uniqueID: 'settings-write', body: t('writeNoChange') });
      setEditing(null);
      form.reset({ value: '', remove: false, isSecret: false });
      return;
    }
    try {
      const result = await mutation.trigger({
        key: editing.key,
        value: values.remove ? null : values.value,
        isSecret: !values.remove && values.isSecret,
      });
      toast({
        type: 'info',
        uniqueID: 'settings-write',
        body: (
          <VStack gap={0.5}>
            <Text type="body" weight="semibold">
              {result.changed ? t('writeSuccess') : t('unchanged')}
            </Text>
            {storageLabel !== null ? <Text type="supporting">{storageLabel}</Text> : null}
            {result.note.length > 0 ? (
              <Text type="supporting" color="secondary">
                {common('hostNote')}: {result.note}
              </Text>
            ) : null}
          </VStack>
        ),
      });
      setEditing(null);
      form.reset({ value: '', remove: false, isSecret: false });
      try {
        await onWritten();
      } catch {
        void 0;
      }
    } catch (error) {
      setWriteError(error);
      setNotApplied(isNotApplied(error));
    }
  });

  return {
    editing,
    error: writeError,
    notApplied,
    errorNote: writeError instanceof ApiError ? writeError.note : null,
    discardOpen,
    storageLabel,
    isSubmitting: mutation.isMutating,
    removeChecked,
    canMarkSecret,
    form,
    openEditor,
    requestClose,
    cancelDiscard,
    confirmDiscard,
    submit,
  };
}
