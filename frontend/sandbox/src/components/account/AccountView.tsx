'use client';

import { useState } from 'react';
import { useTranslations } from 'next-intl';
import { LogOut, RefreshCw, UserCog } from 'lucide-react';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Grid } from '@astryxdesign/core/Grid';
import { Icon } from '@astryxdesign/core/Icon';
import { VStack } from '@astryxdesign/core/VStack';
import { PageLayout } from '@/components/common/PageLayout';
import { AccountIdentityCard } from '@/components/account/AccountIdentityCard';
import { AccountPermissionsCard } from '@/components/account/AccountPermissionsCard';
import { AccountPreferencesCard } from '@/components/account/AccountPreferencesCard';
import { AccountPasswordCard } from '@/components/account/AccountPasswordCard';
import { assignLocation } from '@/components/account/navigation';
import { consoleHref } from '@/lib/api/base';
import { useAdminBase } from '@/lib/location';
import { signOut } from '@/lib/auth/sign-out';
import { useSession } from '@/stores/session';

/** 账户页属性。 */
interface AccountViewProps {
  /** 当前语言，用于路由、偏好与时间格式化。 */
  locale: string;
}

/**
 * 账户页
 *
 * 页头给标题与退出入口；正文先身份、账户范围说明，再接权限清单，右侧是界面偏好与自助改密。
 * 账户与权限来自内存会话，偏好来自本地存储，都没有远端请求；改密失败与进行中
 * 状态由表单卡片自行呈现，退出按钮在请求期间禁用。
 * 没有用户或角色管理：账号数据由身份插件维护，这里只呈现当前会话。
 */
export function AccountView({ locale }: AccountViewProps) {
  const t = useTranslations('account');
  const base = useAdminBase(locale);
  const account = useSession((state) => state.account);
  // 退出登录请求进行中：按钮显示加载态，同时挡住重复点击。
  const [signingOut, setSigningOut] = useState(false);

  /** 退出登录并回到登录页；进行中直接返回。 */
  const signOutNow = async (): Promise<void> => {
    if (signingOut) return;
    setSigningOut(true);
    await signOut();
    assignLocation(consoleHref(base, locale, 'login'));
  };

  if (account === null) {
    return (
      <PageLayout title={t('title')} description={t('subtitle')}>
        <EmptyState
          headingLevel={2}
          title={t('sessionMissingTitle')}
          description={t('sessionMissingDescription')}
          icon={<Icon icon={UserCog} size="lg" color="secondary" />}
          actions={
            <Button
              label={t('reload')}
              variant="secondary"
              icon={<Icon icon={RefreshCw} size="sm" />}
              onClick={() => window.location.reload()}
            />
          }
        />
      </PageLayout>
    );
  }

  return (
    <PageLayout
      title={t('title')}
      description={t('subtitle')}
      actions={
        <Button
          label={t('signOut')}
          variant="secondary"
          icon={<Icon icon={LogOut} size="sm" />}
          isLoading={signingOut}
          isDisabled={signingOut}
          onClick={() => void signOutNow()}
        />
      }
    >
      <VStack gap={5}>
        <AccountIdentityCard account={account} locale={locale} />
        <Banner
          status="info"
          title={t('noUserManagement')}
          description={t('noUserManagementDescription')}
          container="card"
          collapsible={false}
        />
        <Grid columns={{ minWidth: 380, max: 2, repeat: 'fit' }} gap={5}>
          <AccountPermissionsCard account={account} />
          <VStack gap={5}>
            <AccountPreferencesCard locale={locale} />
            <AccountPasswordCard locale={locale} base={base} />
          </VStack>
        </Grid>
      </VStack>
    </PageLayout>
  );
}
