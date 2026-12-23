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
import { CapabilityGate } from '@/components/common/CapabilityGate';
import { AsyncSection } from '@/components/common/AsyncSection';
import { AuditsView } from '@/components/access/AuditsView';
import { AccessRolesSection } from '@/components/access/AccessRolesSection';
import { AccessUsersSection } from '@/components/access/AccessUsersSection';
import { useAccessStatus } from '@/lib/api/hooks';
import { useQueryParams } from '@/lib/query';
import { useSession } from '@/stores/session';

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
  const status = useAccessStatus(true);
  const account = useSession((state) => state.account);
  const canManage = account?.capabilities.accessManage === true;
  const canViewAudits = account?.capabilities.auditsView === true;
  const view = requested === 'roles' || (requested === 'audits' && canViewAudits) ? requested : 'users';
  const [createTicks, setCreateTicks] = useState({ users: 0, roles: 0 });
  const previousView = useRef(view);

  useEffect(() => {
    const previous = previousView.current;
    previousView.current = view;
    if (previous !== view) {
      setCreateTicks((current) => ({ ...current, [previous]: 0 }));
    }
  }, [view]);

  const createButton =
    canManage && view !== 'audits' && status.data?.available === true ? (
      <Button
        label={view === 'roles' ? t('createRole') : t('createUser')}
        variant="primary"
        icon={<Icon icon={Plus} size="sm" />}
        onClick={() => setCreateTicks((current) => ({ ...current, [view]: current[view] + 1 }))}
      />
    ) : undefined;

  return (
    <PageLayout
      title={t('title')}
      description={t('subtitle')}
      actions={createButton}
      headerExtra={
        <QueryTabs
          label={t('views')}
          value={view}
          tabs={[
            { value: 'users', label: t('users') },
            { value: 'roles', label: t('roles') },
            ...(canViewAudits ? [{ value: 'audits', label: t('audits.title') }] : []),
          ]}
        />
      }
    >
      <CapabilityGate capability="accessView" locale={locale}>
        <VStack gap={4} width="100%">
          <AsyncSection
            isLoading={status.isLoading}
            isValidating={status.isValidating}
            error={status.error}
            hasData={status.data !== undefined}
            onRetry={() => void status.mutate()}
          >
            {view === 'audits' ? (
              <AuditsView locale={locale} />
            ) : status.data?.available === true ? (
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
        </VStack>
      </CapabilityGate>
    </PageLayout>
  );
}
