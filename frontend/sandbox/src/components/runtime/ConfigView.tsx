'use client';

import { Fragment, useEffect, useState } from 'react';
import { useTranslations } from 'next-intl';
import { SearchX, Settings2 } from 'lucide-react';
import { Divider } from '@astryxdesign/core/Divider';
import { Section } from '@astryxdesign/core/Section';
import { VStack } from '@astryxdesign/core/VStack';
import { Text } from '@astryxdesign/core/Text';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Icon } from '@astryxdesign/core/Icon';
import { useSettings } from '@/lib/api/hooks';
import { useDesktop } from '@/lib/media';
import { useQueryParams } from '@/lib/query';
import { useSession } from '@/stores/session';
import { AsyncSection } from '@/components/common/AsyncSection';
import { LoadingSection } from '@/components/common/LoadingSection';
import { ConfigToolbar } from '@/components/runtime/config/ConfigToolbar';
import { ConfigSectionCard } from '@/components/runtime/config/ConfigSectionCard';
import { ConfigWriteDialog } from '@/components/runtime/config/ConfigWriteDialog';
import { useConfigSections } from '@/components/runtime/config/use-config-sections';
import { useConfigWrite } from '@/components/runtime/config/use-config-write';

/** 运行时配置视图 */
export function ConfigView() {
  const t = useTranslations('runtime');
  const params = useQueryParams();
  const rawSection = params.get('section');
  const sectionParam = rawSection === null || rawSection.length === 0 ? null : rawSection;
  const [forceAll, setForceAll] = useState(false);
  const [unknownSection, setUnknownSection] = useState<string | null>(null);
  const section = forceAll ? null : sectionParam;
  const settings = useSettings({ section });

  useEffect(() => {
    if (sectionParam === null || forceAll) return;
    if (settings.isLoading || settings.data === undefined) return;
    if (settings.data.entries.length > 0) return;
    setUnknownSection(sectionParam);
    setForceAll(true);
  }, [forceAll, sectionParam, settings.data, settings.isLoading]);

  useEffect(() => {
    setForceAll(false);
    setUnknownSection(null);
  }, [sectionParam]);
  const account = useSession((state) => state.account);
  const canManage = account?.capabilities.settingsManage === true;
  const desktop = useDesktop();
  const sections = useConfigSections(settings.data?.entries, section);
  const write = useConfigWrite({
    storage: settings.data?.storage,
    onWritten: () => settings.mutate(),
  });

  return (
    <VStack gap={0} width="100%">
      <Section variant="transparent" padding={4}>
        <VStack gap={3} width="100%">
          {unknownSection !== null ? (
            <Text type="supporting" color="secondary">
              {t('configSectionUnknown', { section: unknownSection })}
            </Text>
          ) : null}
          <Text type="supporting" color="secondary">
            {t('configRestartHint')}
          </Text>
          {canManage ? null : (
            <Text type="supporting" color="secondary">
              {t('manageForbiddenHint')}
            </Text>
          )}
          <VStack gap={3} width="100%">
            <ConfigToolbar
              sections={sections}
              storageLabel={write.storageLabel}
              desktop={desktop}
              onRefresh={() => void settings.mutate()}
              isRefreshing={settings.isValidating}
            />
          </VStack>
        </VStack>
      </Section>

      <Section variant="transparent" padding={4}>
        <AsyncSection
          isLoading={settings.isLoading}
          isValidating={settings.isValidating}
          error={settings.error}
          hasData={settings.data !== undefined}
          isEmpty={sections.filteredEntries.length === 0}
          onRetry={() => void settings.mutate()}
          skeleton={<LoadingSection rows={8} compact />}
          empty={
            sections.keySearch.trim().length > 0 ? (
              <EmptyState
                title={t('noMatchingEntries')}
                description={t('noMatchingEntriesDescription')}
                icon={<Icon icon={SearchX} size="lg" color="secondary" />}
                isCompact
              />
            ) : (
              <EmptyState
                title={t('noEntries')}
                description={t('noEntriesDescription')}
                icon={<Icon icon={Settings2} size="lg" color="secondary" />}
                isCompact
              />
            )
          }
        >
          <VStack gap={4} width="100%">
            {sections.groups.map((group, index) => (
              <Fragment key={group.section}>
                <ConfigSectionCard
                  section={group.section}
                  rows={group.rows}
                  desktop={desktop}
                  canManage={canManage}
                  onEdit={write.openEditor}
                />
                {index < sections.groups.length - 1 ? <Divider /> : null}
              </Fragment>
            ))}
          </VStack>
        </AsyncSection>
      </Section>

      <ConfigWriteDialog write={write} />
    </VStack>
  );
}
