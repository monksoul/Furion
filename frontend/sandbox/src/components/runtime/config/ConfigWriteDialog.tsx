'use client';

import { Controller } from 'react-hook-form';
import { useTranslations } from 'next-intl';
import { VStack } from '@astryxdesign/core/VStack';
import { HStack } from '@astryxdesign/core/HStack';
import { Banner } from '@astryxdesign/core/Banner';
import { Token } from '@astryxdesign/core/Token';
import { Button } from '@astryxdesign/core/Button';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { AppDialog } from '@/components/common/AppDialog';
import { ConfirmDialog } from '@/components/common/ConfirmDialog';
import { ErrorState } from '@/components/common/ErrorState';
import type { ConfigWriteState } from '@/components/runtime/config/use-config-write';

/** 配置写入对话框属性 */
export interface ConfigWriteDialogProps {
  /** 写入状态与动作 */
  write: ConfigWriteState;
}

/** 配置写入对话框 */
export function ConfigWriteDialog({ write }: ConfigWriteDialogProps) {
  const t = useTranslations('runtime');
  const common = useTranslations('common');
  const {
    editing,
    error,
    notApplied,
    errorNote,
    storageLabel,
    isSubmitting,
    removeChecked,
    canMarkSecret,
    form,
    submit,
  } = write;

  return (
    <>
      <AppDialog
        isOpen={editing !== null && !write.discardOpen}
        onOpenChange={(open) => {
          if (!open) write.requestClose();
        }}
        title={t('writeTitle', { key: editing?.key ?? '' })}
        subtitle={t('writeDescription')}
        size="form"
        footer={
          <HStack gap={2} justify="end" wrap="wrap">
            <Button
              label={common('cancel')}
              variant="secondary"
              isDisabled={isSubmitting}
              onClick={write.requestClose}
            />
            <Button
              label={t('writeConfirm')}
              variant="primary"
              isLoading={isSubmitting}
              isDisabled={isSubmitting}
              onClick={() => void submit()}
            />
          </HStack>
        }
      >
        <VStack
          gap={3}
          as="form"
          onSubmit={(event) => {
            event.preventDefault();
            void submit();
          }}
        >
          <HStack gap={2} vAlign="center" wrap="wrap">
            <Text type="supporting">{storageLabel ?? '—'}</Text>
            {editing?.isSecret ? <Token size="sm" color="yellow" label={t('secret')} /> : null}
          </HStack>
          {editing?.isSecret ? (
            <Text type="supporting" color="secondary">
              {t('secretNotRevealable')}
            </Text>
          ) : null}
          <Controller
            control={form.control}
            name="value"
            render={({ field }) => (
              <TextInput
                label={t('newValue')}
                description={removeChecked ? t('valueRemoveHint') : t('writeBlankHint')}
                type={editing?.isSecret ? 'password' : 'text'}
                value={field.value}
                onChange={field.onChange}
                isDisabled={removeChecked || isSubmitting}
                width="100%"
              />
            )}
          />
          <Controller
            control={form.control}
            name="remove"
            render={({ field }) => (
              <CheckboxInput
                label={t('removeValue')}
                value={field.value}
                onChange={field.onChange}
                isDisabled={isSubmitting}
              />
            )}
          />
          {removeChecked && editing?.isSecret ? (
            <Text type="supporting" color="secondary">
              {t('removeSecretWarning')}
            </Text>
          ) : null}
          {canMarkSecret && !removeChecked ? (
            <Controller
              control={form.control}
              name="isSecret"
              render={({ field }) => (
                <CheckboxInput
                  label={t('markSecret')}
                  description={t('markSecretHint')}
                  value={field.value}
                  onChange={field.onChange}
                  isDisabled={isSubmitting}
                />
              )}
            />
          ) : null}
          {error !== null ? (
            notApplied ? (
              <Banner
                role="alert"
                status="error"
                title={t('writeNotApplied')}
                description={t('writeNotAppliedDescription')}
                collapsible={false}
              >
                {errorNote !== null ? (
                  <Text type="supporting" color="secondary">
                    {common('hostNote')}: {errorNote}
                  </Text>
                ) : null}
              </Banner>
            ) : (
              <ErrorState error={error} compact />
            )
          ) : null}
        </VStack>
      </AppDialog>
      <ConfirmDialog
        isOpen={write.discardOpen}
        onOpenChange={(open) => {
          if (!open) write.cancelDiscard();
        }}
        title={t('dirtyLeave')}
        description={t('dirtyLeaveDescription')}
        actionLabel={common('confirm')}
        tone="danger"
        onAction={write.confirmDiscard}
      />
    </>
  );
}
