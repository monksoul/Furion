'use client';

import { useTranslations } from 'next-intl';
import { Card } from '@astryxdesign/core/Card';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/HStack';
import { VStack } from '@astryxdesign/core/VStack';
import { Text } from '@astryxdesign/core/Text';
import { Token } from '@astryxdesign/core/Token';
import { List, ListItem } from '@astryxdesign/core/List';
import { useTableDensity } from '@/hooks/use-table-density';
import { CopyButton } from '@/components/common/CopyButton';
import type { TrustedAuthor } from '@/lib/api/schemas';

/** 受信作者窄屏列表属性。 */
export interface TrustedAuthorsMobileListProps {
  /** 受信作者行。 */
  authors: TrustedAuthor[];
  /** 当前账号能否撤销运行时指纹。 */
  canTrust: boolean;
  /** 点击撤销入口。 */
  onRevoke: (author: TrustedAuthor) => void;
}

/**
 * 受信作者窄屏列表
 *
 * 表格在窄屏降级为列表：指纹为主标识且可复制，标签、来源与批准人放在说明区；
 * config 来源只读并直接写明由宿主配置维护，admin 来源可撤销。
 */
export function TrustedAuthorsMobileList({ authors, canTrust, onRevoke }: TrustedAuthorsMobileListProps) {
  const t = useTranslations('plugins.trust');
  const density = useTableDensity();

  return (
    <Card padding={4}>
      <List hasDividers density={density}>
        {authors.map((author) => (
          <ListItem
            key={author.fingerprint}
            label={<Text type="code" maxLines={1}>{author.fingerprint}</Text>}
            description={(
              <VStack gap={1}>
                {author.label === null ? null : <Text type="body" maxLines={1}>{author.label}</Text>}
                <HStack gap={2} vAlign="center" wrap="wrap">
                  <Token size="sm" label={author.source === 'config' ? t('sourceConfig') : t('sourceAdmin')} />
                  {author.source === 'config' ? <Text type="supporting" color="secondary">{t('configSourceNote')}</Text> : null}
                </HStack>
                {author.approvedBy === null ? null : (
                  <Text type="supporting" color="secondary" maxLines={1}>{t('approvedBy')}: {author.approvedBy}</Text>
                )}
              </VStack>
            )}
            endContent={(
              <HStack gap={1} vAlign="center">
                <CopyButton text={author.fingerprint} label={t('copyFingerprint')} />
                <Button
                  label={t('revoke')}
                  variant="ghost"
                  size="sm"
                  isDisabled={!canTrust || author.source !== 'admin'}
                  tooltip={author.source === 'config' ? t('configSourceNote') : undefined}
                  onClick={() => onRevoke(author)}
                />
              </HStack>
            )}
          />
        ))}
      </List>
    </Card>
  );
}
