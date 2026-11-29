'use client';

import { useTranslations } from 'next-intl';
import { Card } from '@astryxdesign/core/Card';
import { Collapsible } from '@astryxdesign/core/Collapsible';
import { Heading } from '@astryxdesign/core/Heading';
import { List, ListItem } from '@astryxdesign/core/List';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { StatusLabel } from '@/components/common/StatusLabel';
import type { Account } from '@/lib/api/schemas';
import type { Capability } from '@/lib/authz';

/**
 * 能力分组
 *
 * 分组只负责呈现顺序，能力判定仍由权限码派生结果决定。
 */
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
      'pluginsManage'
    ]
  },
  { key: 'groupHealth', capabilities: ['healthView'] },
  { key: 'groupObservability', capabilities: ['observabilityView'] },
  { key: 'groupSettings', capabilities: ['settingsView', 'settingsManage'] },
  { key: 'groupHost', capabilities: ['hostRestart'] }
];

/** 全部能力项，顺序与分组展示一致。 */
const ALL_CAPABILITIES = CAPABILITY_GROUPS.flatMap((group) => group.capabilities);

/** 权限卡属性。 */
export interface AccountPermissionsCardProps {
  /** 当前账户；能力与原始权限码都由访问令牌声明派生。 */
  account: Account;
}

/**
 * 权限与能力卡
 *
 * 14 项能力按五个分组列出授予结果，原始权限码默认折叠；没有原始码时给出空态说明。
 * 数据来自访问令牌声明，没有请求四态；界面结果只决定入口是否可见，最终拒绝由服务端判定。
 */
export function AccountPermissionsCard({ account }: AccountPermissionsCardProps) {
  const t = useTranslations('account');
  const granted = ALL_CAPABILITIES.filter((capability) => account.capabilities[capability]).length;

  return (
    <Card padding={5}>
      <VStack gap={4}>
        <VStack gap={1}>
          <Heading level={2}>{t('permissions')}</Heading>
          <Text type="supporting" color="secondary">{t('permissionsDescription')}</Text>
          <Text type="supporting">{t('capabilitySummary', { granted, total: ALL_CAPABILITIES.length })}</Text>
        </VStack>
        <VStack gap={1}>
          <Heading level={3}>{t('capabilities')}</Heading>
          <Text type="supporting" color="secondary">{t('permissionSource')}</Text>
        </VStack>
        <VStack gap={4}>
          {CAPABILITY_GROUPS.map((group) => (
            <List
              key={group.key}
              hasDividers
              density="compact"
              header={<Heading level={4}>{t(group.key)}</Heading>}
            >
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
          ))}
        </VStack>
        <Collapsible
          defaultIsOpen={false}
          trigger={<Text type="supporting" color="secondary">{t('rawPermissions')}</Text>}
        >
          <VStack gap={2}>
            {account.permissions.length === 0 ? (
              <Text type="supporting" color="secondary">{t('noPermissionsDescription')}</Text>
            ) : (
              <VStack gap={1}>
                {account.permissions.map((permission) => (
                  <Text key={permission} type="code" wordBreak="break-all">{permission}</Text>
                ))}
              </VStack>
            )}
            {account.permissions.includes('*') ? (
              <Text type="supporting" color="secondary">{t('wildcardPermissions')}</Text>
            ) : null}
          </VStack>
        </Collapsible>
      </VStack>
    </Card>
  );
}
