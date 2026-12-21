'use client';

import { Controller, type UseFormReturn } from 'react-hook-form';
import { useLocale, useTranslations } from 'next-intl';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { FileInput } from '@astryxdesign/core/FileInput';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { formatBytes } from '@/lib/host-monitor';
import { PACKAGE_EXTENSION } from '@/lib/plugins/package-file';
import type { PackageUploadValues } from '@/components/plugins/package-upload-model';

/** 插件包上传字段属性 */
export interface PackageUploadFieldsProps {
  /** 上传表单 */
  form: UseFormReturn<PackageUploadValues>;
  /** 是否为升级用途 */
  upgrading: boolean;
  /** 是否有特权选项权限 */
  canTrust: boolean;
}

/** 插件包上传字段 */
export function PackageUploadFields({ form, upgrading, canTrust }: PackageUploadFieldsProps) {
  const t = useTranslations('plugins');
  const rootT = useTranslations();
  const locale = useLocale();
  return (
    <VStack gap={3}>
      <VStack gap={1}>
        <Controller
          control={form.control}
          name="file"
          render={({ field, fieldState }) => {
            const file = field.value instanceof File ? field.value : null;
            return (
              <VStack gap={1}>
                <FileInput
                  label={t('installForm.fileLabel')}
                  description={t('installForm.fileHint')}
                  mode="dropzone"
                  value={file}
                  onChange={(files) => {
                    const next = Array.isArray(files) ? (files[0] ?? null) : files;
                    field.onChange(next);
                  }}
                  accept={PACKAGE_EXTENSION}
                  isRequired
                  placeholder={t('installForm.chooseFile')}
                  status={
                    fieldState.error
                      ? { type: 'error', message: rootT(fieldState.error.message ?? 'validation.packageRequired') }
                      : undefined
                  }
                />
                {file !== null ? (
                  <Text type="supporting" color="secondary" hasTabularNumbers>
                    {t('installForm.fileSize', { size: formatBytes(file.size, locale) })}
                  </Text>
                ) : null}
              </VStack>
            );
          }}
        />
        <Text type="supporting" color="secondary">
          {t('installForm.maxSizeHint')}
        </Text>
        <Text type="supporting" color="secondary">
          {t('upload.retainFileHint')}
        </Text>
      </VStack>
      {upgrading ? (
        <Controller
          control={form.control}
          name="allowDowngrade"
          render={({ field }) => (
            <CheckboxInput
              label={t('upgradeForm.allowDowngrade')}
              description={t('upgradeForm.allowDowngradeHint')}
              value={field.value}
              onChange={field.onChange}
            />
          )}
        />
      ) : null}
      {canTrust ? (
        <VStack gap={2}>
          <Controller
            control={form.control}
            name="allowUnsigned"
            render={({ field }) => (
              <CheckboxInput
                label={t('installForm.allowUnsigned')}
                description={t('installForm.allowUnsignedHint')}
                value={field.value}
                onChange={field.onChange}
              />
            )}
          />
          <Controller
            control={form.control}
            name="confirmSystem"
            render={({ field }) => (
              <CheckboxInput
                label={t('installForm.confirmSystem')}
                description={t('installForm.confirmSystemHint')}
                value={field.value}
                onChange={field.onChange}
              />
            )}
          />
        </VStack>
      ) : (
        <Text type="supporting" color="secondary">
          {t('installForm.privilegedHint')}
        </Text>
      )}
    </VStack>
  );
}
