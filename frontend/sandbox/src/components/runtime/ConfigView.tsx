'use client';

import { useTranslations } from 'next-intl';
import { SearchX, Settings2 } from 'lucide-react';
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

/**
 * 运行时配置视图
 *
 * 选中配置节时只请求该节，减少首包；未选节时请求全部并按顶层节分组，
 * 键名搜索跨全部节过滤。写入成功后按服务端返回的 changed/note 与存储形态提示，
 * 失败时保留输入并展示后端说明；没有写入权限时配置只读。
 */
export function ConfigView() {
  const t = useTranslations('runtime');
  const params = useQueryParams();
  const rawSection = params.get('section');
  const section = rawSection === null || rawSection.length === 0 ? null : rawSection;
  const settings = useSettings({ section });
  const account = useSession((state) => state.account);
  const canManage = account?.capabilities.settingsManage === true;
  const desktop = useDesktop();
  const sections = useConfigSections(settings.data?.entries, section);
  const write = useConfigWrite({
    storage: settings.data?.storage,
    onWritten: () => settings.mutate()
  });

  return (
    <VStack gap={4} width="100%">
      <ConfigToolbar
        sections={sections}
        storageLabel={write.storageLabel}
        desktop={desktop}
        onRefresh={() => void settings.mutate()}
        isRefreshing={settings.isValidating}
      />

      <VStack gap={1}>
        <Text type="supporting" color="secondary">{t('configRestartHint')}</Text>
        {section === null ? <Text type="supporting" color="secondary">{t('configGroupingHint')}</Text> : null}
        {sections.hasSecrets ? <Text type="supporting" color="secondary">{t('secretNotRevealable')}</Text> : null}
        {canManage ? null : <Text type="supporting" color="secondary">{t('manageForbiddenHint')}</Text>}
      </VStack>

      <AsyncSection
        isLoading={settings.isLoading}
        isValidating={settings.isValidating}
        error={settings.error}
        hasData={settings.data !== undefined}
        isEmpty={sections.filteredEntries.length === 0}
        onRetry={() => void settings.mutate()}
        skeleton={<LoadingSection rows={8} compact />}
        empty={
          sections.keySearch.trim().length > 0
            ? <EmptyState title={t('noMatchingEntries')} description={t('noMatchingEntriesDescription')} icon={<Icon icon={SearchX} size="lg" color="secondary" />} isCompact />
            : <EmptyState title={t('noEntries')} description={t('noEntriesDescription')} icon={<Icon icon={Settings2} size="lg" color="secondary" />} isCompact />
        }
      >
        <VStack gap={4} width="100%">
          {sections.groups.map((group) => (
            <ConfigSectionCard
              key={group.section}
              section={group.section}
              rows={group.rows}
              desktop={desktop}
              canManage={canManage}
              onEdit={write.openEditor}
            />
          ))}
        </VStack>
      </AsyncSection>

      <ConfigWriteDialog write={write} />
    </VStack>
  );
}
