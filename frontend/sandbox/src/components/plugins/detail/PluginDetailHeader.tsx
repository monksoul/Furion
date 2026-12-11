'use client';

import type { ReactNode } from 'react';
import { useLocale, useTranslations } from 'next-intl';
import { ArrowLeft, ArrowRight, Play } from 'lucide-react';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Code } from '@astryxdesign/core/Code';
import { Heading } from '@astryxdesign/core/Heading';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { Section } from '@astryxdesign/core/Section';
import { Text } from '@astryxdesign/core/Text';
import { Token } from '@astryxdesign/core/Token';
import { VStack } from '@astryxdesign/core/VStack';
import { consoleHref } from '@/lib/api/base';
import { formatDateTime } from '@/lib/format';
import { pluginTrustKey } from '@/lib/enums';
import { useAdminBase } from '@/lib/location';
import { goToQueryUrl } from '@/lib/query';
import { usePluginSlotLabel } from '@/hooks/use-enum-label';
import { pluginStateDotTone, pluginTrustDotTone } from '@/lib/status-tone';
import { useSession } from '@/stores/session';
import { ExternalText } from '@/components/common/ExternalText';
import { PluginIcon } from '@/components/plugins/PluginRowItem';
import { StatusLabel } from '@/components/common/StatusLabel';
import type { PluginDetail } from '@/lib/api/schemas';

/** 详情头部属性 */
export interface PluginDetailHeaderProps {
  /** 插件详情数据 */
  plugin: PluginDetail;
  /** 列表行里的公开地址 */
  publicPath: string | null;
  /** 是否显示系统插件信任提示 */
  showsSystemTrustWarning: boolean;
  /** 动作条 */
  actions: ReactNode;
  /** 是否允许从失败摘要重新启用 */
  canReEnable: boolean;
  /** 失败摘要里的重新启用动作 */
  onReEnable: () => void;
  /** 返回插件列表 */
  onBack: () => void;
}

/** 插件详情头部 */
export function PluginDetailHeader({
  plugin,
  publicPath,
  showsSystemTrustWarning,
  actions,
  canReEnable,
  onReEnable,
  onBack,
}: PluginDetailHeaderProps) {
  const t = useTranslations('plugins');
  const common = useTranslations('common');
  const locale = useLocale();
  const base = useAdminBase(locale);
  const slotLabel = usePluginSlotLabel();
  const canViewEvents = useSession((state) => state.account?.capabilities.observabilityView === true);
  const state = plugin.identity.state;
  const developer = plugin.identity.source === 'developer';
  const failure = plugin.identity.failure;
  const openEvents = (): void => {
    goToQueryUrl(
      consoleHref(base, locale, 'observe?view=events&plugin=' + encodeURIComponent(plugin.identity.pluginId)),
    );
  };

  return (
    <Section variant="transparent" padding={4}>
      <VStack gap={3}>
        <HStack>
          <Button
            label={t('backToList')}
            variant="ghost"
            size="sm"
            icon={<Icon icon={ArrowLeft} size="sm" />}
            onClick={onBack}
          />
        </HStack>
        <HStack gap={3} justify="between" vAlign="start" wrap="wrap">
          <HStack gap={3} vAlign="center">
            <PluginIcon iconUrl={plugin.about.iconUrl} size={40} />
            <VStack gap={1}>
              <HStack gap={2} vAlign="center" wrap="wrap">
                <Heading level={2} maxLines={1}>
                  {plugin.identity.name}
                </Heading>
                <StatusLabel label={t(state)} tone={pluginStateDotTone(state)} />
                {plugin.deployment.system ? <Token size="sm" label={t('systemBadge')} /> : null}
                {developer ? <Token size="sm" label={t('developerBadge')} /> : null}
              </HStack>
              <HStack gap={2} vAlign="center" wrap="wrap">
                <Text type="supporting" color="secondary" maxLines={1}>
                  {plugin.identity.pluginId}
                </Text>
                <Code>{plugin.identity.version}</Code>
                {publicPath !== null ? <ExternalText value={publicPath} newTabLabel={common('openInNewTab')} /> : null}
              </HStack>
              <HStack gap={3} vAlign="center" wrap="wrap">
                <Text type="supporting" color="secondary">
                  {t('table.source')}: {developer ? t('sourceDeveloper') : t('sourceInstalled')}
                </Text>
                <Text type="supporting" color="secondary">
                  {t('slot')}: {slotLabel(plugin.deployment.slot)}
                </Text>
                <StatusLabel
                  label={t(pluginTrustKey(plugin.identity.trustStatus ?? 'unknown'))}
                  tone={pluginTrustDotTone(plugin.identity.trustStatus ?? 'unknown')}
                />
                <Text type="supporting" color="secondary">
                  {t('installedAt')}: {formatDateTime(plugin.identity.installedAtUtc, locale)}
                </Text>
              </HStack>
            </VStack>
          </HStack>
          {actions}
        </HStack>
        {failure !== null ? (
          <Banner
            status="error"
            title={t('failureSummary')}
            description={
              <Text type="supporting" maxLines={3}>
                {failure}
              </Text>
            }
            endContent={
              canViewEvents || canReEnable ? (
                <HStack gap={2} vAlign="center" wrap="wrap">
                  {canViewEvents ? (
                    <Button
                      label={t('failureViewEvents')}
                      variant="secondary"
                      size="sm"
                      endContent={<Icon icon={ArrowRight} size="sm" />}
                      onClick={openEvents}
                    />
                  ) : null}
                  {canReEnable ? (
                    <Button
                      label={t('failureReEnable')}
                      variant="secondary"
                      size="sm"
                      icon={<Icon icon={Play} size="sm" />}
                      onClick={onReEnable}
                    />
                  ) : null}
                </HStack>
              ) : undefined
            }
          />
        ) : null}
        {showsSystemTrustWarning ? (
          <Banner
            status="warning"
            title={t('systemTrustRequiredTitle')}
            description={t('systemTrustRequiredDescription')}
          />
        ) : null}
        {developer ? (
          <Banner status="info" title={t('developerSourceTitle')} description={t('developerSourceDescription')} />
        ) : null}
      </VStack>
    </Section>
  );
}
