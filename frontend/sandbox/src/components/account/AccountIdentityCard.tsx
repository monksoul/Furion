'use client';

import { useEffect, useState } from 'react';
import { useTranslations } from 'next-intl';
import { Avatar } from '@astryxdesign/core/Avatar';
import { Card } from '@astryxdesign/core/Card';
import { Grid } from '@astryxdesign/core/Grid';
import { HStack } from '@astryxdesign/core/HStack';
import { Heading } from '@astryxdesign/core/Heading';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Text } from '@astryxdesign/core/Text';
import { Token } from '@astryxdesign/core/Token';
import { VStack } from '@astryxdesign/core/VStack';
import { getRefreshTokenExpiresAt } from '@/lib/auth/session';
import { formatDateTime } from '@/lib/format';
import type { Account } from '@/lib/api/schemas';

/** 空文本占位符。 */
const EMPTY_TEXT = '—';

/** 身份卡属性。 */
export interface AccountIdentityCardProps {
  /** 当前账户，来自内存会话。 */
  account: Account;
  /** 当前语言，用于刷新令牌到期时间格式化。 */
  locale: string;
}

/**
 * 身份与会话卡
 *
 * 身份数据来自内存会话，没有首屏加载、空态与错误态；刷新令牌到期在挂载后读取，
 * 宿主未公开时显示明确说明。最终身份仍以服务端令牌为准。
 */
export function AccountIdentityCard({ account, locale }: AccountIdentityCardProps) {
  const t = useTranslations('account');
  // 刷新令牌到期只存在浏览器会话存储，挂载后再读，首屏保持空值。
  const [refreshExpiry, setRefreshExpiry] = useState<string | null>(null);

  useEffect(() => {
    setRefreshExpiry(getRefreshTokenExpiresAt());
  }, []);

  const user = account.user;
  const displayName = user.displayName ?? user.username ?? t('profile');

  return (
    <Card padding={5}>
      <VStack gap={4}>
        <VStack gap={1}>
          <Heading level={2}>{t('profile')}</Heading>
          <Text type="supporting" color="secondary">{t('profileDescription')}</Text>
        </VStack>
        <Grid columns={{ minWidth: 260, max: 2, repeat: 'fit' }} gap={6} align="start">
          <HStack gap={4} vAlign="center">
            <Avatar name={displayName} size="lg" />
            <VStack gap={1}>
              <Heading level={3} maxLines={1}>{displayName}</Heading>
              <Text type="supporting" maxLines={1}>{user.email ?? user.username ?? EMPTY_TEXT}</Text>
              <HStack gap={1} wrap="wrap">
                {user.roles.length === 0 ? (
                  <Text type="supporting" color="secondary">{t('noRoles')}</Text>
                ) : (
                  user.roles.map((role) => <Token key={role} label={role} size="sm" />)
                )}
              </HStack>
            </VStack>
          </HStack>
          <MetadataList columns={1} label={{ position: 'start' }}>
            <MetadataListItem label={t('displayName')}>{displayName}</MetadataListItem>
            <MetadataListItem label={t('username')}>{user.username ?? EMPTY_TEXT}</MetadataListItem>
            <MetadataListItem label={t('tenant')}>
              <Text wordBreak="break-all">{account.tenantId ?? EMPTY_TEXT}</Text>
            </MetadataListItem>
            <MetadataListItem label={t('refreshTokenExpiresAt')}>
              <Text hasTabularNumbers>
                {refreshExpiry !== null ? formatDateTime(refreshExpiry, locale) : t('sessionUnavailable')}
              </Text>
            </MetadataListItem>
          </MetadataList>
        </Grid>
      </VStack>
    </Card>
  );
}
