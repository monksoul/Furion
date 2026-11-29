'use client';

import { useTranslations } from 'next-intl';
import { Code } from '@astryxdesign/core/Code';
import { Heading } from '@astryxdesign/core/Heading';
import { List, ListItem } from '@astryxdesign/core/List';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { PluginDetailCard } from '@/components/plugins/detail/PluginDetailCard';
import type { PluginDetail } from '@/lib/api/schemas';

/** 依赖卡片属性。 */
export interface PluginDependenciesCardProps {
  /** 插件依赖。 */
  dependencies: PluginDetail['dependencies'];
  /** 随包 NuGet 依赖。 */
  nugetPackages: PluginDetail['nugetPackages'];
}

/** 插件依赖：声明的插件依赖与随包 NuGet 组件。 */
export function PluginDependenciesCard({ dependencies, nugetPackages }: PluginDependenciesCardProps) {
  const t = useTranslations('plugins');

  return (
    <PluginDetailCard title={t('dependencies')} description={t('dependenciesDescription')}>
      <VStack gap={3}>
        <Heading level={3}>{t('pluginDependencies')}</Heading>
        {dependencies.length === 0 ? (
          <Text type="supporting" color="secondary">{t('noDependenciesDescription')}</Text>
        ) : (
          <List hasDividers density="compact">
            {dependencies.map((dependency) => (
              <ListItem key={dependency.id} label={dependency.id} endContent={<Text type="supporting" color="secondary">{dependency.constraint}</Text>} />
            ))}
          </List>
        )}
        <Heading level={3}>{t('nugetPackages')}</Heading>
        {Object.keys(nugetPackages).length === 0 ? (
          <Text type="supporting" color="secondary">{t('noPackagesDescription')}</Text>
        ) : (
          <List hasDividers density="compact">
            {Object.entries(nugetPackages).map(([id, version]) => (
              <ListItem key={id} label={id} endContent={<Code>{version}</Code>} />
            ))}
          </List>
        )}
      </VStack>
    </PluginDetailCard>
  );
}
