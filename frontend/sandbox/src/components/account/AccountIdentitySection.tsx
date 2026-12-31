'use client';

import { useEffect, useState } from 'react';
import { useTranslations } from 'next-intl';
import { LogOut, UserCog } from 'lucide-react';
import { Avatar } from '@astryxdesign/core/Avatar';
import { Button } from '@astryxdesign/core/Button';
import { Grid } from '@astryxdesign/core/Grid';
import { HStack } from '@astryxdesign/core/HStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Icon } from '@astryxdesign/core/Icon';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Text } from '@astryxdesign/core/Text';
import { Token } from '@astryxdesign/core/Token';
import { useToast } from '@astryxdesign/core/Toast';
import { VStack } from '@astryxdesign/core/VStack';
import { AccountProfileDialog, type AccountProfileFormValues } from '@/components/account/AccountProfileDialog';
import { PageSection } from '@/components/common/PageSection';
import { getRefreshTokenExpiresAt, renewAccessToken } from '@/lib/auth/session';
import { fetchSessionAccount } from '@/lib/api/queries/session';
import { useUpdateProfile } from '@/lib/api/hooks';
import { formatDateTime } from '@/lib/format';
import type { Account } from '@/lib/api/schemas';
import { useSession } from '@/stores/session';

/** 空文本占位符 */
const EMPTY_TEXT = '—';

/** 身份与会话区块属性 */
export interface AccountIdentitySectionProps {
  /** 当前账户 */
  account: Account;
  /** 当前语言 */
  locale: string;
  /** 退出请求是否进行中 */
  isSigningOut: boolean;
  /** 退出登录回调 */
  onSignOut: () => void;
}

/** 身份与会话区块 */
export function AccountIdentitySection({ account, locale, isSigningOut, onSignOut }: AccountIdentitySectionProps) {
  const t = useTranslations('account');
  const toast = useToast();
  const updateProfile = useUpdateProfile();
  const [refreshExpiry, setRefreshExpiry] = useState<string | null>(null);
  const [isEditing, setIsEditing] = useState(false);
  const [saveError, setSaveError] = useState<unknown>(null);

  useEffect(() => {
    setRefreshExpiry(getRefreshTokenExpiresAt());
  }, []);

  const user = account.user;
  const displayName = user.displayName ?? user.username ?? t('profile');

  const saveProfile = async (values: AccountProfileFormValues): Promise<void> => {
    setSaveError(null);
    try {
      await updateProfile.trigger({
        displayName: values.displayName.trim(),
        email: values.email.trim().length > 0 ? values.email.trim() : null,
      });
    } catch (error) {
      setSaveError(error);
      return;
    }
    setIsEditing(false);
    toast({ body: t('profileSaved'), type: 'info', uniqueID: 'account-profile-saved' });
    try {
      const outcome = await renewAccessToken(true);
      if (outcome === 'renewed') {
        useSession.getState().setAuthenticated(await fetchSessionAccount());
      } else {
        toast({ body: t('sessionRefreshFailed'), type: 'error', uniqueID: 'account-session-refresh' });
      }
    } catch {
      toast({ body: t('sessionRefreshFailed'), type: 'error', uniqueID: 'account-session-refresh' });
    }
  };

  return (
    <PageSection
      title={t('profile')}
      description={t('profileDescription')}
      action={
        <HStack gap={2} vAlign="center" wrap="wrap">
          <Button
            label={t('editProfile')}
            variant="secondary"
            icon={<Icon icon={UserCog} size="sm" />}
            isDisabled={isSigningOut || updateProfile.isMutating}
            onClick={() => setIsEditing(true)}
          />
          <Button
            label={t('signOut')}
            variant="secondary"
            icon={<Icon icon={LogOut} size="sm" />}
            isLoading={isSigningOut}
            isDisabled={isSigningOut}
            onClick={onSignOut}
          />
        </HStack>
      }
    >
      <VStack gap={4}>
        <Grid columns={{ minWidth: 260, max: 2, repeat: 'fit' }} gap={6} align="start">
          <HStack gap={4} vAlign="center">
            <Avatar name={displayName} size="lg" />
            <VStack gap={1}>
              <Heading level={3} maxLines={1}>
                {displayName}
              </Heading>
              <Text type="supporting" maxLines={1}>
                {user.email ?? user.username ?? EMPTY_TEXT}
              </Text>
              <HStack gap={1} wrap="wrap">
                {user.roles.length === 0 ? (
                  <Text type="supporting" color="secondary">
                    {t('noRoles')}
                  </Text>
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
      <AccountProfileDialog
        isOpen={isEditing}
        onOpenChange={(open) => {
          if (!open) {
            setIsEditing(false);
            setSaveError(null);
          }
        }}
        displayName={user.displayName ?? ''}
        email={user.email ?? ''}
        isSaving={updateProfile.isMutating}
        saveError={saveError}
        onSave={(values) => void saveProfile(values)}
      />
    </PageSection>
  );
}
