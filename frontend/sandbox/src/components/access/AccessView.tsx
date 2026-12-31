'use client';

import { useEffect, useRef, useState } from 'react';
import { useTranslations } from 'next-intl';
import { Plus, ShieldCheck } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Icon } from '@astryxdesign/core/Icon';
import { VStack } from '@astryxdesign/core/VStack';
import { PageLayout } from '@/components/common/PageLayout';
import { QueryTabs } from '@/components/common/QueryTabs';
import { QueryViewNotice } from '@/components/common/QueryViewNotice';
import { CapabilityGate } from '@/components/common/CapabilityGate';
import { AsyncSection } from '@/components/common/AsyncSection';
import { AuditsView } from '@/components/access/AuditsView';
import { AccessRolesSection } from '@/components/access/AccessRolesSection';
import { AccessUsersSection } from '@/components/access/AccessUsersSection';
import { useAccessStatus } from '@/lib/api/hooks';
import { useQueryParams } from '@/lib/query';
import { useSession } from '@/stores/session';

/** 访问工作区视图 */
type AccessViewKind = 'users' | 'roles' | 'audits';

/** 访问工作区属性 */
export interface AccessViewProps {
  /** 当前语言 */
  locale: string;
}

/** 访问工作区 */
export function AccessView({ locale }: AccessViewProps) {
  const t = useTranslations('access');
  const params = useQueryParams();
  const requested = params.get('view');
  const account = useSession((state) => state.account);
  const canManage = account?.capabilities.accessManage === true;
  const canViewAccess = account?.capabilities.accessView === true;
  const canViewAudits = account?.capabilities.auditsView === true;
  const knownView =
    requested === null || requested === '' || requested === 'users' || requested === 'roles' || requested === 'audits';
  const unknownView = !knownView;
  const auditsForbidden = requested === 'audits' && !canViewAudits && canViewAccess;
  const accessForbidden = (requested === 'users' || requested === 'roles') && !canViewAccess && canViewAudits;
  const fallbackView: AccessViewKind = canViewAccess ? 'users' : canViewAudits ? 'audits' : 'users';
  const view: AccessViewKind =
    requested === 'audits'
      ? canViewAudits
        ? 'audits'
        : fallbackView
      : requested === 'roles'
        ? canViewAccess
          ? 'roles'
          : fallbackView
        : requested === 'users'
          ? canViewAccess
            ? 'users'
            : fallbackView
          : fallbackView;
  const status = useAccessStatus(canViewAccess && view !== 'audits');
  const [createTicks, setCreateTicks] = useState({ users: 0, roles: 0 });
  const previousView = useRef(view);

  useEffect(() => {
    const previous = previousView.current;
    previousView.current = view;
    if (previous !== view && previous !== 'audits') {
      setCreateTicks((current) => ({ ...current, [previous]: 0 }));
    }
  }, [view]);

  const tabs = [
    ...(canViewAccess
      ? [
          { value: 'users', label: t('users') },
          { value: 'roles', label: t('roles') },
        ]
      : []),
    ...(canViewAudits ? [{ value: 'audits', label: t('audits.title') }] : []),
  ];

  const createButton =
    canManage && canViewAccess && view !== 'audits' && status.data?.available === true ? (
      <Button
        label={view === 'roles' ? t('createRole') : t('createUser')}
        variant="primary"
        icon={<Icon icon={Plus} size="sm" />}
        onClick={() => setCreateTicks((current) => ({ ...current, [view]: current[view] + 1 }))}
      />
    ) : undefined;

  const content =
    view === 'audits' ? (
      <AuditsView locale={locale} />
    ) : (
      <AsyncSection
        isLoading={status.isLoading}
        isValidating={status.isValidating}
        error={status.error}
        hasData={status.data !== undefined}
        onRetry={() => void status.mutate()}
      >
        {status.data?.available === true ? (
          view === 'roles' ? (
            <AccessRolesSection providerPluginId={status.data.providerPluginId} createTick={createTicks.roles} />
          ) : (
            <AccessUsersSection providerPluginId={status.data.providerPluginId} createTick={createTicks.users} />
          )
        ) : (
          <EmptyState
            headingLevel={2}
            title={t('unavailableTitle')}
            description={t('unavailableDescription')}
            icon={<Icon icon={ShieldCheck} size="lg" color="secondary" />}
          />
        )}
      </AsyncSection>
    );

  return (
    <PageLayout
      title={t('title')}
      description={t('subtitle')}
      actions={createButton}
      headerExtra={
        <VStack gap={2} width="100%">
          {tabs.length > 0 ? <QueryTabs label={t('views')} value={view} tabs={tabs} /> : null}
          {unknownView ? (
            <QueryViewNotice titleKey="common.noticeUnknownView" descriptionKey="common.noticeUnknownViewDescription" />
          ) : null}
          {auditsForbidden ? (
            <QueryViewNotice
              titleKey="access.noticeAuditsForbidden"
              descriptionKey="access.noticeAuditsForbiddenDescription"
            />
          ) : null}
          {accessForbidden ? (
            <QueryViewNotice
              titleKey="access.noticeAccessForbidden"
              descriptionKey="access.noticeAccessForbiddenDescription"
            />
          ) : null}
        </VStack>
      }
    >
      <CapabilityGate capabilities={['accessView', 'auditsView']} locale={locale}>
        <VStack gap={4} width="100%">
          {content}
        </VStack>
      </CapabilityGate>
    </PageLayout>
  );
}
