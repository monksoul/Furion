'use client';

import { useEffect, useState } from 'react';
import { useTranslations } from 'next-intl';
import { LogOut } from 'lucide-react';
import { Avatar } from '@astryxdesign/core/Avatar';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Grid } from '@astryxdesign/core/Grid';
import { HStack } from '@astryxdesign/core/HStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Icon } from '@astryxdesign/core/Icon';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Text } from '@astryxdesign/core/Text';
import { Token } from '@astryxdesign/core/Token';
import { VStack } from '@astryxdesign/core/VStack';
import { PageSection } from '@/components/common/PageSection';
import { getRefreshTokenExpiresAt } from '@/lib/auth/session';
import { formatDateTime } from '@/lib/format';
import type { Account } from '@/lib/api/schemas';

/** 空文本占位符 */
const EMPTY_TEXT = '—';

/** 身份与会话区块属性 */
export interface AccountIdentitySectionProps {
  /** 当前账户，来自内存会话 */
  account: Account;
  /** 当前语言 */
  locale: string;
  /** 退出请求是否进行中 */
  isSigningOut: boolean;
  /** 退出登录回调 */
  onSignOut: () => void;
}

/** 身份与会话区块，显示用户资料与令牌到期时间 */
export function AccountIdentitySection({ account, locale, isSigningOut, onSignOut }: AccountIdentitySectionProps) {
  const t = useTranslations('account');
  // 刷新令牌到期时间在挂载后读取
  const [refreshExpiry, setRefreshExpiry] = useState<string | null>(null);

  useEffect(() => {
    setRefreshExpiry(getRefreshTokenExpiresAt());
  }, []);

  const user = account.user;
  const displayName = user.displayName ?? user.username ?? t('profile');

  return (
    <PageSection
      title={t('profile')}
      description={t('profileDescription')}
      action={(
        <Button
          label={t('signOut')}
          variant="secondary"
          icon={<Icon icon={LogOut} size="sm" />}
          isLoading={isSigningOut}
          isDisabled={isSigningOut}
          onClick={onSignOut}
        />
      )}
    >
      <VStack gap={4}>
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
        <Banner
          status="info"
          title={t('noUserManagement')}
          description={t('noUserManagementDescription')}
          container="card"
          collapsible={false}
        />
      </VStack>
    </PageSection>
  );
}
