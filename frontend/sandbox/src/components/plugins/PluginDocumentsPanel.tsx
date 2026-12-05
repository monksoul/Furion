'use client';

import { useTranslations } from 'next-intl';
import { VStack } from '@astryxdesign/core/VStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Section } from '@astryxdesign/core/Section';
import { Text } from '@astryxdesign/core/Text';
import { Collapsible } from '@astryxdesign/core/Collapsible';
import { CodeBlock } from '@astryxdesign/core/CodeBlock';
import type { PluginDocuments } from '@/lib/api/schemas';

/** 文档最多渲染的字符数 */
const MAX_RENDER_CHARS = 20_000;

interface PluginDocumentsPanelProps {
  /** 根文档 */
  documents: PluginDocuments | null | undefined;
}

type DocumentEntry = {
  key: 'readme' | 'license' | 'changelog';
  labelKey: 'readme' | 'licenseDocument' | 'changelog';
  text: string | null;
};

/** 插件根文档 */
export function PluginDocumentsPanel({ documents }: PluginDocumentsPanelProps) {
  const t = useTranslations('plugins');
  if (documents === null || documents === undefined) return null;

  const entries: DocumentEntry[] = [
    { key: 'readme', labelKey: 'readme', text: documents.readme },
    { key: 'license', labelKey: 'licenseDocument', text: documents.license },
    { key: 'changelog', labelKey: 'changelog', text: documents.changelog },
  ];
  const available = entries.filter((entry) => entry.text !== null && entry.text.trim().length > 0);

  return (
    <Section variant="transparent" padding={4}>
      <VStack gap={3}>
        <VStack gap={1}>
          <Heading level={3} accessibilityLevel={2}>
            {t('documents')}
          </Heading>
          <Text type="supporting" color="secondary">
            {t('documentsDescription')}
          </Text>
        </VStack>
        {available.length === 0 ? (
          <Text type="supporting" color="secondary">
            {t('documentsEmpty')}
          </Text>
        ) : (
          <VStack gap={1}>
            {available.map((entry) => {
              const content = entry.text ?? '';
              const truncated = content.length > MAX_RENDER_CHARS;
              return (
                <Collapsible
                  key={entry.key}
                  defaultIsOpen={false}
                  trigger={
                    <Text type="body" weight="medium">
                      {t(entry.labelKey)}
                    </Text>
                  }
                >
                  <VStack gap={1} width="100%">
                    <CodeBlock
                      code={truncated ? content.slice(0, MAX_RENDER_CHARS) : content}
                      language="markdown"
                      container="section"
                      hasLanguageLabel={false}
                      hasCopyButton
                      isWrapped
                      maxHeight={360}
                      width="100%"
                    />
                    {truncated ? (
                      <Text type="supporting" color="secondary">
                        {t('documentsTruncated', { count: String(MAX_RENDER_CHARS) })}
                      </Text>
                    ) : null}
                  </VStack>
                </Collapsible>
              );
            })}
          </VStack>
        )}
      </VStack>
    </Section>
  );
}
