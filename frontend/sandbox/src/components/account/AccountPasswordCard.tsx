'use client';

import { useTranslations } from 'next-intl';
import { Card } from '@astryxdesign/core/Card';
import { Heading } from '@astryxdesign/core/Heading';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { ChangePasswordFields } from '@/components/account/ChangePasswordFields';

/** 自助改密卡属性。 */
export interface AccountPasswordCardProps {
  /** 当前语言，用于失败诊断与回到登录页的路由。 */
  locale: string;
  /** 控制台挂载前缀。 */
  base: string;
}

/**
 * 自助改密卡
 *
 * 表单没有首屏取数，四态落在提交动作上：空闲、提交中、失败（含重试与诊断）、
 * 成功（清会话并回登录页）。成功提示由登录页读取一次性 flash 文案展示。
 */
export function AccountPasswordCard({ locale, base }: AccountPasswordCardProps) {
  const t = useTranslations('account');

  return (
    <Card padding={5}>
      <VStack gap={4}>
        <VStack gap={1}>
          <Heading level={2}>{t('changePassword')}</Heading>
          <Text type="supporting" color="secondary">{t('changePasswordDescription')}</Text>
        </VStack>
        <ChangePasswordFields locale={locale} base={base} />
      </VStack>
    </Card>
  );
}
