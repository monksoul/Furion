'use client';

import { useTranslations } from 'next-intl';
import { VStack } from '@astryxdesign/core/VStack';
import { HStack } from '@astryxdesign/core/HStack';
import { StackItem } from '@astryxdesign/core/Stack';
import { Divider } from '@astryxdesign/core/Divider';
import { Heading } from '@astryxdesign/core/Heading';
import { Section } from '@astryxdesign/core/Section';
import { Text } from '@astryxdesign/core/Text';
import { Collapsible } from '@astryxdesign/core/Collapsible';
import { CodeBlock } from '@astryxdesign/core/CodeBlock';
import { Markdown } from '@astryxdesign/core/Markdown';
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

/** 拦截 Markdown 文档中的站外链接并显示到新窗口 */
function handleDocumentLink(href: string): false | void {
  if (href.startsWith('http://') || href.startsWith('https://')) {
    window.open(href, '_blank', 'noopener,noreferrer');
    return false;
  }
  if (href.startsWith('#')) return;
  return false;
}

/** Markdown 文档（README、CHANGELOG） */
function MarkdownDocument({ text }: { text: string }) {
  const t = useTranslations('plugins');
  const truncated = text.length > MAX_RENDER_CHARS;

  return (
    <VStack gap={1} width="100%">
      <Markdown headingLevelStart={3} density="compact" contentWidth={760} onLinkClick={handleDocumentLink}>
        {truncated ? text.slice(0, MAX_RENDER_CHARS) : text}
      </Markdown>
      {truncated ? (
        <Text type="supporting" color="secondary">
          {t('documentsTruncated', { count: String(MAX_RENDER_CHARS) })}
        </Text>
      ) : null}
    </VStack>
  );
}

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
              const text = entry.text ?? '';
              return (
                <Collapsible
                  key={entry.key}
                  defaultIsOpen={entry.key === 'readme'}
                  trigger={
                    <HStack gap={2} vAlign="center" width="100%">
                      <Text type="body" weight="bold">
                        {t(entry.labelKey)}
                      </Text>
                      <StackItem size="fill">
                        <Divider />
                      </StackItem>
                    </HStack>
                  }
                >
                  {entry.key === 'license' ? (
                    <CodeBlock
                      code={text.length > MAX_RENDER_CHARS ? text.slice(0, MAX_RENDER_CHARS) : text}
                      language="text"
                      container="section"
                      hasLanguageLabel={false}
                      hasCopyButton
                      isWrapped
                      maxHeight={360}
                      width="100%"
                    />
                  ) : (
                    <MarkdownDocument text={text} />
                  )}
                </Collapsible>
              );
            })}
          </VStack>
        )}
      </VStack>
    </Section>
  );
}
