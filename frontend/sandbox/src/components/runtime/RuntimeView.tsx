'use client';

import { useTranslations } from 'next-intl';
import { ShieldX } from 'lucide-react';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Code } from '@astryxdesign/core/Code';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { consoleHref } from '@/lib/api/base';
import { useAdminBase } from '@/lib/location';
import { readQueryView } from '@/lib/query-view';
import { useQueryParams } from '@/lib/query';
import { SANDBOX_PERMISSIONS } from '@/lib/authz';
import { useSession } from '@/stores/session';
import { PageLayout } from '@/components/common/PageLayout';
import { QueryTabs } from '@/components/common/QueryTabs';
import { QueryViewNotice } from '@/components/common/QueryViewNotice';
import { HostView } from '@/components/runtime/HostView';
import { ConfigView } from '@/components/runtime/ConfigView';

/** 两个运行时视图，顺序即页签顺序。 */
const VIEWS = ['host', 'config'] as const;

/**
 * 无权访问运行时工作区时的说明
 *
 * 文案与 CapabilityGate 保持一致；本视图接受两个能力，逐个列出能力名。
 */
function PermissionNotice({ locale }: { locale: string }) {
  const t = useTranslations('forbidden');
  const runtimeT = useTranslations('runtime');
  const base = useAdminBase(locale);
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
        <Text type="supporting" color="secondary">{t('requiredPermission')}</Text>
        <Code>{SANDBOX_PERMISSIONS.settingsView}</Code>
        <Text type="supporting" color="secondary">{runtimeT('gateOr')}</Text>
        <Code>{SANDBOX_PERMISSIONS.hostRestart}</Code>
      </HStack>
    </Banner>
  );
}

/** 运行时工作区属性。 */
export interface RuntimeViewProps {
  /** 当前语言。 */
  locale: string;
}

/**
 * 运行时工作区
 *
 * 账号具备 settingsView 或 hostRestart 任一能力即可进入；有 settingsView 时才出现配置页签，
 * 只有重启能力时固定显示宿主视图。缺少两项能力时给出与 CapabilityGate 一致的无权限说明。
 */
export function RuntimeView({ locale }: RuntimeViewProps) {
  const t = useTranslations('runtime');
  const params = useQueryParams();
  const account = useSession((state) => state.account);
  const canConfig = account?.capabilities.settingsView === true;
  const canEnter = canConfig || account?.capabilities.hostRestart === true;
  const parsed = readQueryView(params.get('view'), VIEWS, 'host');
  const configBlocked = parsed.view === 'config' && !canConfig;
  const view = canConfig ? parsed.view : 'host';
  const notices = [
    parsed.unknown ? (
      <QueryViewNotice key="unknown" titleKey="common.noticeUnknownView" descriptionKey="common.noticeUnknownViewDescription" />
    ) : null,
    configBlocked ? (
      <QueryViewNotice key="config" titleKey="runtime.configViewForbidden" descriptionKey="runtime.configViewForbiddenDescription" />
    ) : null
  ].filter((notice) => notice !== null);
  return (
    <PageLayout
      title={t('title')}
      description={t('subtitle')}
      actions={canConfig ? (
        <QueryTabs
          label={t('title')}
          value={view}
          tabs={[
            { value: VIEWS[0], label: t('hostView') },
            { value: VIEWS[1], label: t('configView') }
          ]}
        />
      ) : undefined}
      headerExtra={notices.length > 0 ? <VStack gap={2} width="100%">{notices}</VStack> : undefined}
    >
      {!canEnter ? <PermissionNotice locale={locale} /> : view === 'config' ? <ConfigView /> : <HostView locale={locale} />}
    </PageLayout>
  );
}
