'use client';

import { useTranslations } from 'next-intl';
import { ShieldX } from 'lucide-react';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Code } from '@astryxdesign/core/Code';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { Text } from '@astryxdesign/core/Text';
import { consoleHref } from '@/lib/api/base';
import { useAdminBase } from '@/lib/location';
import { SANDBOX_PERMISSIONS, type Capability } from '@/lib/authz';
import { useSession } from '@/stores/session';

/** 能力门控属性 */
export interface CapabilityGateProps {
  /** 访问该工作区需要的能力 */
  capability?: Capability;
  /** 访问该工作区需要的任意一种能力 */
  capabilities?: readonly Capability[];
  /** 当前语言 */
  locale: string;
  /** 具备能力时渲染的工作区内容 */
  children: React.ReactNode;
}

/** 账户具备指定能力时渲染内容 */
export function CapabilityGate({ capability, capabilities, locale, children }: CapabilityGateProps) {
  const t = useTranslations('forbidden');
  const base = useAdminBase(locale);
  const account = useSession((state) => state.account);
  const required: readonly Capability[] = capabilities ?? (capability === undefined ? [] : [capability]);
  if (required.some((entry) => account?.capabilities[entry] === true)) {
    return <>{children}</>;
  }
  return (
    <Banner
      role="alert"
      status="warning"
      title={t('title')}
      description={t('description')}
      icon={<Icon icon={ShieldX} size="lg" />}
      collapsible={false}
      endContent={
        <Button
          label={t('home')}
          variant="secondary"
          size="sm"
          onClick={() => window.location.assign(consoleHref(base, locale, 'overview'))}
        />
      }
    >
      <HStack gap={2} vAlign="center" wrap="wrap">
        <Text type="supporting" color="secondary">
          {t('requiredPermission')}
        </Text>
        <Code>{required.map((entry) => SANDBOX_PERMISSIONS[entry]).join(' / ')}</Code>
      </HStack>
    </Banner>
  );
}
