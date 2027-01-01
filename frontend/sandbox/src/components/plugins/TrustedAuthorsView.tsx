'use client';

import { useEffect, useState } from 'react';
import { useForm, Controller } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { useTranslations } from 'next-intl';
import { z } from 'zod';
import { Plus, RefreshCw, ShieldCheck } from 'lucide-react';
import { Badge } from '@astryxdesign/core/Badge';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { IconButton } from '@astryxdesign/core/IconButton';
import { Section } from '@astryxdesign/core/Section';
import { Table, pixel } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { Token } from '@astryxdesign/core/Token';
import { useToast } from '@astryxdesign/core/Toast';
import { VStack } from '@astryxdesign/core/VStack';
import { useApproveAuthorMutation, useRevokeAuthorMutation, useTrustedAuthors } from '@/lib/api/hooks';
import { ApiError } from '@/lib/errors';
import { serverErrorField } from '@/lib/server-field-errors';
import { useDesktop } from '@/lib/media';
import { useSession } from '@/stores/session';
import { useTableDensity } from '@/hooks/use-table-density';
import { useRefreshAfterWrite } from '@/hooks/use-refresh-after-write';
import { AppDialog } from '@/components/common/AppDialog';
import { AsyncSection } from '@/components/common/AsyncSection';
import { ConfirmDialog } from '@/components/common/ConfirmDialog';
import { CopyButton } from '@/components/common/CopyButton';
import { ErrorState } from '@/components/common/ErrorState';
import { LoadingSection } from '@/components/common/LoadingSection';
import { TrustedAuthorsMobileList } from '@/components/plugins/TrustedAuthorsMobileList';
import type { TrustedAuthor } from '@/lib/api/schemas';

/** 受信作者输入校验 */
const AuthorSchema = z.object({
  fingerprint: z
    .string()
    .trim()
    .regex(/^[0-9A-Fa-f]{64}$/, 'validation.fingerprintFormat'),
  label: z.string().trim().max(64, 'validation.labelMax'),
});

type AuthorValues = z.infer<typeof AuthorSchema>;

/** 受信作者表格 */
function TrustedAuthorsTable({
  authors,
  canTrust,
  onRevoke,
}: {
  authors: TrustedAuthor[];
  canTrust: boolean;
  onRevoke: (author: TrustedAuthor) => void;
}) {
  const t = useTranslations('plugins.trust');
  const common = useTranslations('common');
  const pluginsT = useTranslations('plugins');
  const density = useTableDensity();
  return (
    <Table
      data={authors}
      density={density}
      hasHover
      textOverflow="truncate"
      columns={[
        {
          key: 'fingerprint',
          header: pluginsT('fingerprint'),
          width: pixel(340),
          renderCell: (row) => (
            <HStack gap={1} vAlign="center">
              <Text type="code" maxLines={1}>
                {String(row.fingerprint ?? '')}
              </Text>
              <CopyButton text={String(row.fingerprint ?? '')} label={t('copyFingerprint')} />
            </HStack>
          ),
        },
        {
          key: 'label',
          header: t('label'),
          renderCell: (row) =>
            row.label === null ? (
              <Text type="supporting" color="secondary">
                —
              </Text>
            ) : (
              <Text type="body" maxLines={1}>
                {String(row.label)}
              </Text>
            ),
        },
        {
          key: 'source',
          header: t('source'),
          width: pixel(110),
          renderCell: (row) => (
            <Token size="sm" label={row.source === 'config' ? t('sourceConfig') : t('sourceAdmin')} />
          ),
        },
        {
          key: 'approvedBy',
          header: t('approvedBy'),
          renderCell: (row) =>
            row.approvedBy === null ? (
              <Text type="supporting" color="secondary">
                —
              </Text>
            ) : (
              <Text type="body" maxLines={1}>
                {String(row.approvedBy)}
              </Text>
            ),
        },
        {
          key: 'actions',
          header: common('actions'),
          width: pixel(90),
          renderCell: (row) => (
            <Button
              label={t('revoke')}
              variant="ghost"
              size="sm"
              isDisabled={!canTrust || row.source !== 'admin'}
              tooltip={row.source === 'config' ? t('configSourceNote') : undefined}
              onClick={() => {
                const author = authors.find((entry) => entry.fingerprint === row.fingerprint);
                if (author !== undefined) onRevoke(author);
              }}
            />
          ),
        },
      ]}
    />
  );
}

/** 添加受信作者的错误 */
function AddAuthorError({ error }: { error: unknown }) {
  const t = useTranslations('plugins.trust');
  const apiError = error instanceof ApiError ? error : null;
  if (apiError === null || (apiError.status !== 403 && apiError.status !== 404 && apiError.status !== 400)) {
    return <ErrorState error={error} compact />;
  }
  const base = apiError.status === 403 ? 'errorForbidden' : apiError.status === 404 ? 'errorNotFound' : 'errorInvalid';
  return (
    <Banner status="error" title={t(base + 'Title')} description={t(base)} collapsible={false}>
      <Text type="supporting" color="secondary">
        {t('hostMessage')}: {apiError.message}
      </Text>
    </Banner>
  );
}

/** 添加受信作者对话框 */
function AddAuthorDialog({
  isOpen,
  onOpenChange,
  onAdded,
}: {
  isOpen: boolean;
  onOpenChange: (open: boolean) => void;
  onAdded: () => Promise<void>;
}) {
  const t = useTranslations('plugins.trust');
  const common = useTranslations('common');
  const rootT = useTranslations();
  const approve = useApproveAuthorMutation();
  const [error, setError] = useState<unknown>(null);
  const hasFingerprintError = serverErrorField(error, { fingerprint: 'fingerprint' }) === 'fingerprint';
  const form = useForm<AuthorValues>({
    resolver: zodResolver(AuthorSchema),
    defaultValues: { fingerprint: '', label: '' },
    mode: 'onSubmit',
  });

  useEffect(() => {
    if (isOpen) setError(null);
  }, [isOpen]);

  const submit = form.handleSubmit(async (values) => {
    setError(null);
    try {
      await approve.trigger({
        fingerprint: values.fingerprint.toUpperCase(),
        label: values.label.length > 0 ? values.label : null,
      });
      form.reset({ fingerprint: '', label: '' });
      onOpenChange(false);
      await onAdded();
    } catch (cause) {
      setError(cause);
    }
  });

  return (
    <AppDialog isOpen={isOpen} onOpenChange={onOpenChange} title={t('addTitle')} size="form">
      <VStack
        gap={3}
        as="form"
        onSubmit={(event) => {
          event.preventDefault();
          void submit();
        }}
      >
        <Controller
          control={form.control}
          name="fingerprint"
          render={({ field, fieldState }) => (
            <TextInput
              label={t('fingerprintLabel')}
              description={t('fingerprintHint')}
              value={field.value}
              onChange={(next) => {
                if (error !== null) setError(null);
                field.onChange(next);
              }}
              isRequired
              width="100%"
              status={
                fieldState.error
                  ? { type: 'error', message: rootT(fieldState.error.message ?? 'validation.fingerprintFormat') }
                  : hasFingerprintError
                    ? { type: 'error', message: rootT('validation.fingerprintFormat') }
                    : undefined
              }
            />
          )}
        />
        <Controller
          control={form.control}
          name="label"
          render={({ field, fieldState }) => (
            <TextInput
              label={t('labelLabel')}
              placeholder={t('labelPlaceholder')}
              value={field.value}
              onChange={(next) => {
                if (error !== null) setError(null);
                field.onChange(next);
              }}
              width="100%"
              status={
                fieldState.error
                  ? { type: 'error', message: rootT(fieldState.error.message ?? 'validation.labelMax') }
                  : undefined
              }
            />
          )}
        />
        {error !== null ? <AddAuthorError error={error} /> : null}
        <HStack gap={2} justify="end">
          <Button label={common('cancel')} variant="secondary" onClick={() => onOpenChange(false)} />
          <Button
            type="submit"
            label={t('add')}
            variant="primary"
            isLoading={approve.isMutating}
            isDisabled={approve.isMutating}
          />
        </HStack>
      </VStack>
    </AppDialog>
  );
}

/** 撤销受信作者确认框 */
function RevokeAuthorConfirm({
  target,
  isPending,
  onConfirm,
  onOpenChange,
}: {
  target: TrustedAuthor | null;
  isPending: boolean;
  onConfirm: () => void;
  onOpenChange: (open: boolean) => void;
}) {
  const t = useTranslations('plugins.trust');
  return (
    <ConfirmDialog
      isOpen={target !== null}
      onOpenChange={onOpenChange}
      title={t('revokeTitle')}
      description={t('revokeDescription')}
      actionLabel={t('revoke')}
      onAction={onConfirm}
      isActionLoading={isPending}
      tone="danger"
    />
  );
}

/** 受信作者视图 */
export function TrustedAuthorsView() {
  const t = useTranslations('plugins.trust');
  const commonT = useTranslations('common');
  const account = useSession((state) => state.account);
  const desktop = useDesktop();
  const authors = useTrustedAuthors();
  const revoke = useRevokeAuthorMutation();
  const toast = useToast();
  const refreshAfterWrite = useRefreshAfterWrite();
  const [addOpen, setAddOpen] = useState(false);
  const [revokeTarget, setRevokeTarget] = useState<TrustedAuthor | null>(null);
  const [revokeError, setRevokeError] = useState<unknown>(null);
  const canTrust = account?.capabilities.pluginsTrust === true || account?.capabilities.pluginsManage === true;
  const rows = authors.data ?? [];

  const handleAdded = async (): Promise<void> => {
    await refreshAfterWrite(() => authors.mutate());
    toast({ body: t('added'), type: 'info', uniqueID: 'trusted-author-added' });
  };

  const doRevoke = async (): Promise<void> => {
    if (revokeTarget === null) return;
    setRevokeError(null);
    try {
      await revoke.trigger({ fingerprint: revokeTarget.fingerprint });
    } catch (error) {
      setRevokeTarget(null);
      setRevokeError(error);
      return;
    }
    setRevokeTarget(null);
    await refreshAfterWrite(() => authors.mutate());
    toast({ body: t('revoked'), type: 'info', uniqueID: 'trusted-author-revoked' });
  };

  return (
    <VStack gap={0} width="100%">
      <Section variant="transparent" padding={4}>
        <VStack gap={3}>
          <HStack gap={3} justify="between" vAlign="center" wrap="wrap" width="100%">
            <HStack gap={2} vAlign="center" wrap="wrap">
              <Text type="supporting" color="secondary">
                {t('description')}
              </Text>
              {authors.data !== undefined ? (
                <Badge variant="neutral" label={t('count', { count: rows.length })} />
              ) : null}
            </HStack>
            <HStack gap={2} vAlign="center">
              <IconButton
                label={commonT('refresh')}
                tooltip={commonT('refresh')}
                variant="ghost"
                size="sm"
                isLoading={authors.isValidating}
                icon={<Icon icon={RefreshCw} size="sm" />}
                onClick={() => void authors.mutate()}
              />
              {canTrust ? (
                <Button
                  label={t('add')}
                  variant="primary"
                  icon={<Icon icon={Plus} size="sm" />}
                  onClick={() => setAddOpen(true)}
                />
              ) : null}
            </HStack>
          </HStack>
          {revokeError !== null ? <ErrorState error={revokeError} compact /> : null}
          <AsyncSection
            isLoading={authors.isLoading}
            isValidating={authors.isValidating}
            error={authors.error}
            hasData={authors.data !== undefined}
            isEmpty={rows.length === 0}
            onRetry={() => void authors.mutate()}
            skeleton={<LoadingSection rows={4} compact />}
            empty={
              <EmptyState
                title={t('empty')}
                description={t('emptyDescription')}
                isCompact
                icon={<Icon icon={ShieldCheck} size="lg" />}
              />
            }
          >
            {desktop ? (
              <TrustedAuthorsTable
                authors={rows}
                canTrust={canTrust}
                onRevoke={(author) => {
                  setRevokeError(null);
                  setRevokeTarget(author);
                }}
              />
            ) : (
              <TrustedAuthorsMobileList
                authors={rows}
                canTrust={canTrust}
                onRevoke={(author) => {
                  setRevokeError(null);
                  setRevokeTarget(author);
                }}
              />
            )}
          </AsyncSection>
        </VStack>
      </Section>
      <AddAuthorDialog isOpen={addOpen} onOpenChange={setAddOpen} onAdded={handleAdded} />
      <RevokeAuthorConfirm
        target={revokeTarget}
        isPending={revoke.isMutating}
        onOpenChange={(open) => {
          if (!open) setRevokeTarget(null);
        }}
        onConfirm={() => void doRevoke()}
      />
    </VStack>
  );
}
