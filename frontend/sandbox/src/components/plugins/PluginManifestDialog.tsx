'use client';

import { useEffect, useState } from 'react';
import { useTranslations } from 'next-intl';
import { Braces } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { CodeBlock } from '@astryxdesign/core/CodeBlock';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { Selector } from '@astryxdesign/core/Selector';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { usePluginManifest } from '@/lib/api/hooks';
import { AppDialog } from '@/components/common/AppDialog';
import { ErrorState } from '@/components/common/ErrorState';
import { LoadingSection } from '@/components/common/LoadingSection';

/** 插件清单对话框属性 */
export interface PluginManifestDialogProps {
  /** 打开的插件标识 */
  pluginId: string | null;
  /** 打开状态变化回调 */
  onOpenChange: (open: boolean) => void;
}

/** 把清单原文排成缩进格式，解析失败时原样返回 */
function formatManifest(content: string): string {
  try {
    return JSON.stringify(JSON.parse(content), null, 2);
  } catch {
    return content;
  }
}

/** 插件清单对话框 */
export function PluginManifestDialog({ pluginId, onOpenChange }: PluginManifestDialogProps) {
  const t = useTranslations('plugins.manifest');
  const common = useTranslations('common');
  const manifest = usePluginManifest(pluginId);
  const [selectedFile, setSelectedFile] = useState<string | null>(null);
  const payload = manifest.data !== undefined && manifest.data.pluginId === pluginId ? manifest.data : undefined;
  const documents = payload?.documents ?? [];
  const current = documents.find((document) => document.fileName === selectedFile) ?? documents[0];

  useEffect(() => {
    setSelectedFile(null);
  }, [pluginId]);

  const close = (): void => onOpenChange(false);

  return (
    <AppDialog
      isOpen={pluginId !== null}
      onOpenChange={(open) => {
        if (!open) close();
      }}
      title={t('title')}
      subtitle={pluginId ?? undefined}
      size="settings"
      footer={
        <HStack gap={2} justify="end">
          <Button label={common('close')} variant="secondary" size="sm" onClick={close} />
        </HStack>
      }
    >
      <VStack gap={3} width="100%">
        <Text type="supporting" color="secondary">
          {t('description')}
        </Text>
        {payload === undefined ? (
          manifest.error !== undefined ? (
            <ErrorState
              error={manifest.error}
              onRetry={() => void manifest.mutate()}
              isRetrying={manifest.isValidating}
              compact
            />
          ) : (
            <LoadingSection rows={8} compact />
          )
        ) : documents.length === 0 ? (
          <EmptyState
            title={t('emptyTitle')}
            description={t('emptyDescription')}
            icon={<Icon icon={Braces} size="lg" color="secondary" />}
            isCompact
          />
        ) : (
          <>
            {documents.length > 1 ? (
              <Selector
                label={t('fileLabel')}
                value={current?.fileName ?? ''}
                onChange={(value: string | null) => setSelectedFile(value)}
                options={documents.map((document) => ({
                  value: document.fileName,
                  label:
                    document.culture === null
                      ? document.fileName + ' · ' + t('baseLabel')
                      : document.fileName + ' · ' + document.culture,
                }))}
                size="sm"
                variant="secondary"
                width="100%"
              />
            ) : null}
            {current?.culture != null ? (
              <Text type="supporting" color="secondary">
                {t('localizedHint')}
              </Text>
            ) : null}
            {current !== undefined ? (
              <CodeBlock
                code={formatManifest(current.content)}
                language="json"
                title={current.fileName}
                hasLanguageLabel={false}
                hasLineNumbers
                hasCopyButton
                container="card"
                width="100%"
                maxHeight={480}
              />
            ) : null}
          </>
        )}
      </VStack>
    </AppDialog>
  );
}
