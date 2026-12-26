'use client';

import { useState } from 'react';
import { useTranslations } from 'next-intl';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Collapsible } from '@astryxdesign/core/Collapsible';
import { Grid } from '@astryxdesign/core/Grid';
import { Heading } from '@astryxdesign/core/Heading';
import { HStack } from '@astryxdesign/core/HStack';
import { List, ListItem } from '@astryxdesign/core/List';
import { Section } from '@astryxdesign/core/Section';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { AppDialog } from '@/components/common/AppDialog';
import { PageSection } from '@/components/common/PageSection';
import { StatusLabel } from '@/components/common/StatusLabel';
import type { Account } from '@/lib/api/schemas';
import type { Capability } from '@/lib/authz';

/** 能力分组 */
const CAPABILITY_GROUPS: ReadonlyArray<{ key: string; capabilities: readonly Capability[] }> = [
  {
    key: 'groupPlugins',
    capabilities: [
      'pluginsView',
      'pluginsInstall',
      'pluginsUpgrade',
      'pluginsEnable',
      'pluginsDisable',
      'pluginsReload',
      'pluginsUninstall',
      'pluginsTrust',
      'pluginsManage',
    ],
  },
  { key: 'groupHealth', capabilities: ['healthView'] },
  { key: 'groupObservability', capabilities: ['observabilityView'] },
  { key: 'groupSettings', capabilities: ['settingsView', 'settingsManage'] },
  { key: 'groupHost', capabilities: ['hostView', 'hostRestart', 'hostCollectGarbage'] },
  { key: 'groupAccess', capabilities: ['accessView', 'accessManage', 'auditsView'] },
];

/** 全部能力项 */
const ALL_CAPABILITIES = CAPABILITY_GROUPS.flatMap((group) => group.capabilities);

/** 权限与能力区块属性 */
export interface AccountPermissionsSectionProps {
  /** 当前账户 */
  account: Account;
}

/** 单个能力分组列表 */
function CapabilityGroup({
  group,
  account,
  t,
}: {
  group: (typeof CAPABILITY_GROUPS)[number];
  account: Account;
  t: ReturnType<typeof useTranslations>;
}) {
  return (
    <List hasDividers density="compact" header={<Heading level={4}>{t(group.key)}</Heading>}>
      {group.capabilities.map((capability) => (
        <ListItem
          key={capability}
          label={t('cap_' + capability)}
          endContent={
            <StatusLabel
              label={account.capabilities[capability] ? t('capabilityGranted') : t('capabilityDenied')}
              tone={account.capabilities[capability] ? 'success' : 'neutral'}
            />
          }
        />
      ))}
    </List>
  );
}

/** 权限与能力区块 */
export function AccountPermissionsSection({ account }: AccountPermissionsSectionProps) {
  const t = useTranslations('account');
  const common = useTranslations('common');
  const [detailsOpen, setDetailsOpen] = useState(false);
  const granted = ALL_CAPABILITIES.filter((capability) => account.capabilities[capability]).length;
  const [pluginsGroup, ...restGroups] = CAPABILITY_GROUPS;

  return (
    <>
      <Section variant="transparent" padding={4}>
        <Banner
          status="info"
          title={t('noUserManagement')}
          description={t('noUserManagementDescription')}
          container="card"
          collapsible={false}
        />
      </Section>
      <PageSection title={t('permissions')} description={t('permissionsDescription')}>
        <HStack gap={3} vAlign="center" justify="between" wrap="wrap">
          <Text type="supporting">{t('capabilitySummary', { granted, total: ALL_CAPABILITIES.length })}</Text>
          <Button label={t('permissionsDetails')} variant="secondary" size="sm" onClick={() => setDetailsOpen(true)} />
        </HStack>
      </PageSection>
      <AppDialog
        isOpen={detailsOpen}
        onOpenChange={setDetailsOpen}
        title={t('capabilities')}
        subtitle={t('permissionSource')}
        footer={
          <HStack gap={2} justify="end">
            <Button label={common('close')} variant="secondary" size="sm" onClick={() => setDetailsOpen(false)} />
          </HStack>
        }
      >
        <VStack gap={3}>
          <Grid columns={{ minWidth: 340, max: 2, repeat: 'fit' }} gap={6} align="start">
            {pluginsGroup !== undefined ? <CapabilityGroup group={pluginsGroup} account={account} t={t} /> : null}
            <Grid columns={{ minWidth: 180, max: 2, repeat: 'fit' }} gap={4} align="start">
              {restGroups.map((group) => (
                <CapabilityGroup key={group.key} group={group} account={account} t={t} />
              ))}
            </Grid>
          </Grid>
          <Collapsible
            defaultIsOpen={false}
            trigger={
              <Text type="supporting" color="secondary">
                {t('rawPermissions')}
              </Text>
            }
          >
            <VStack gap={2}>
              {account.permissions.length === 0 ? (
                <Text type="supporting" color="secondary">
                  {t('noPermissionsDescription')}
                </Text>
              ) : (
                <VStack gap={1}>
                  {account.permissions.map((permission) => (
                    <Text key={permission} type="code" wordBreak="break-all">
                      {permission}
                    </Text>
                  ))}
                </VStack>
              )}
              {account.permissions.includes('*') ? (
                <Text type="supporting" color="secondary">
                  {t('wildcardPermissions')}
                </Text>
              ) : null}
            </VStack>
          </Collapsible>
        </VStack>
      </AppDialog>
    </>
  );
}
