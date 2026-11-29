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

/** 写入表单取值。 */
export interface WriteValues {
  /** 新值；空串表示不改动该键。 */
  value: string;
  /** 是否移除该键，勾选后写入 null。 */
  remove: boolean;
}

/** 配置写入的选项。 */
export interface ConfigWriteOptions {
  /** 服务端存储形态；未知形态为 undefined。 */
  storage: string | undefined;
  /** 写入成功后的回读动作。 */
  onWritten: () => Promise<unknown>;
}

/** 配置写入的状态与动作。 */
export interface ConfigWriteState {
  /** 正在编辑的条目；null 表示对话框关闭。 */
  editing: SettingsEntry | null;
  /** 写入失败的错误；null 表示没有错误。 */
  error: unknown;
  /** 失败是否属于写入器不可用、改动未应用。 */
  notApplied: boolean;
  /** 后端随失败给出的原文说明；没有时为空。 */
  errorNote: string | null;
  /** 是否展示未保存离开确认。 */
  discardOpen: boolean;
  /** 存储形态文案；未知形态为 null。 */
  storageLabel: string | null;
  /** 是否正在提交。 */
  isSubmitting: boolean;
  /** 勾选移除后输入框停用。 */
  removeChecked: boolean;
  /** 写入表单，供对话框绑定字段。 */
  form: UseFormReturn<WriteValues>;
  /** 打开写入对话框并复位表单。 */
  openEditor: (entry: SettingsEntry) => void;
  /** 请求关闭；有未保存修改时先弹确认。 */
  requestClose: () => void;
  /** 取消离开确认，保留输入。 */
  cancelDiscard: () => void;
  /** 确认放弃修改并关闭。 */
  confirmDiscard: () => void;
  /** 提交写入；空值表示不改动。 */
  submit: () => Promise<void>;
}

/** 写入器不可用：503 或后端改用该错误码返回时都按“未应用”呈现。 */
function isNotApplied(error: unknown): boolean {
  return error instanceof ApiError && (error.status === 503 || error.code === 'configuration.unavailable');
}

/**
 * 运行时配置写入
 *
 * 表单、脏状态与离开确认都在这里维护；空值提交不改动任何键，勾选移除提交 null。
 * 写入成功后按服务端 changed/note 与存储形态提示；失败保留输入并展示后端说明，
 * 其中 503 明确标记为“改动未应用”。
 *
 * @param options 存储形态与成功后的回读动作
 * @returns 写入状态与动作
 */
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
    defaultValues: { value: '', remove: false },
    mode: 'onSubmit'
  });
  // 渲染期读取 formState 才会订阅脏状态；事件回调里读取可能拿到旧值。
  const formDirty = form.formState.isDirty;
  // 勾选移除后输入框停用，也不要求新值。
  const removeChecked = form.watch('remove');
  const storageLabel = storage === 'file' ? t('storageFile') : storage === 'memory' ? t('storageMemory') : null;

  /** 打开写入对话框：清空上次错误并复位表单。 */
  const openEditor = (entry: SettingsEntry): void => {
    setEditing(entry);
    setWriteError(null);
    setNotApplied(false);
    form.reset({ value: '', remove: false });
  };

  /** 请求关闭对话框；有未保存修改时先确认。 */
  const requestClose = (): void => {
    if (formDirty) {
      setDiscardOpen(true);
      return;
    }
    setEditing(null);
  };

  /** 取消离开确认，保留已输入的内容。 */
  const cancelDiscard = (): void => {
    setDiscardOpen(false);
  };

  /** 确认放弃修改并关闭对话框。 */
  const confirmDiscard = (): void => {
    setDiscardOpen(false);
    setEditing(null);
    form.reset({ value: '', remove: false });
  };

  const submit = form.handleSubmit(async (values) => {
    if (editing === null) return;
    setWriteError(null);
    setNotApplied(false);
    // 留空且未勾选移除：不发送请求，也不改写任何键。
    if (!values.remove && values.value.length === 0) {
      toast({ type: 'info', uniqueID: 'settings-write', body: t('writeNoChange') });
      setEditing(null);
      form.reset({ value: '', remove: false });
      return;
    }
    try {
      const result = await mutation.trigger({ key: editing.key, value: values.remove ? null : values.value });
      toast({
        type: 'info',
        uniqueID: 'settings-write',
        body: (
          <VStack gap={0.5}>
            <Text type="body" weight="semibold">{result.changed ? t('writeSuccess') : t('unchanged')}</Text>
            {storageLabel !== null ? <Text type="supporting">{storageLabel}</Text> : null}
            {result.note.length > 0
              ? <Text type="supporting" color="secondary">{common('hostNote')}: {result.note}</Text>
              : null}
          </VStack>
        )
      });
      setEditing(null);
      form.reset({ value: '', remove: false });
      // 写入已受理；回读失败只影响列表，不把成功改写成失败。
      try {
        await onWritten();
      } catch {
        // 列表错误由页面四态展示。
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
    form,
    openEditor,
    requestClose,
    cancelDiscard,
    confirmDiscard,
    submit
  };
}
