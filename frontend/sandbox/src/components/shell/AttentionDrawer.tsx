'use client';

import { useTranslations } from 'next-intl';
import { ArrowRight, CheckCircle2, RotateCcw } from 'lucide-react';
import { Drawer, DrawerHeader } from '@astryxdesign/core/Drawer';
import { Layout, LayoutContent, LayoutFooter } from '@astryxdesign/core/Layout';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack } from '@astryxdesign/core/HStack';
import { VStack } from '@astryxdesign/core/VStack';
import { Text } from '@astryxdesign/core/Text';
import { Button } from '@astryxdesign/core/Button';
import { Icon } from '@astryxdesign/core/Icon';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { StatusLabel } from '@/components/common/StatusLabel';
import { ErrorState } from '@/components/common/ErrorState';
import { consoleHref } from '@/lib/api/base';
import { goToQueryUrl } from '@/lib/query';
import { useAdminBase } from '@/lib/location';
import type { AppLocale } from '@/lib/constants';
import { useSession } from '@/stores/session';
import { useUi } from '@/stores/ui';
import { useAttention, useAttentionLabels, type AttentionItem } from '@/hooks/use-attention';
import { attentionIconTone, attentionPresentation } from '@/lib/attention-presentation';
import { useAttentionOverlays } from '@/hooks/use-attention-overlays';

/** 待处理抽屉属性。 */
interface AttentionDrawerProps {
  /** 当前语言。 */
  locale: AppLocale;
}

/**
 * 待处理抽屉
 *
 * 列出仍需运维者决定的事项，每类条目给出与 `attention-presentation` 一致的
 * 唯一动作：健康打开健康详情，残留打开残留诊断，待重启与待清理跳转到插件
 * 待处理视图；待重启条目额外提供宿主重启入口。动作先关闭抽屉再打开下一个面。
 *
 * @param props.locale 当前语言
 */
export function AttentionDrawer({ locale }: AttentionDrawerProps) {
  const t = useTranslations('attention');
  const pluginT = useTranslations('plugins.attention');
  const base = useAdminBase(locale);
  const open = useUi((state) => state.attentionOpen);
  const setOpen = useUi((state) => state.setAttentionOpen);
  const account = useSession((state) => state.account);
  const labels = useAttentionLabels();
  const overlays = useAttentionOverlays(locale);
  const attention = useAttention({
    plugins: account?.capabilities.pluginsView === true,
    health: account?.capabilities.healthView === true
  });

  /** 关闭抽屉并打开插件待处理页。 */
  const openPlugins = (): void => {
    setOpen(false);
    goToQueryUrl(consoleHref(base, locale, 'plugins?view=attention'));
  };

  /** 关闭抽屉并打开该类条目的唯一动作面。 */
  const runAction = (item: AttentionItem): void => {
    const presentation = attentionPresentation(item.kind, item.status, item.reason);
    setOpen(false);
    if (presentation.action === 'open-health') {
      overlays.openHealth(item.pluginId);
      return;
    }
    if (presentation.action === 'open-residue') {
      overlays.openResidue(item.pluginId);
      return;
    }
    goToQueryUrl(consoleHref(base, locale, 'plugins?view=attention'));
  };

  /** 关闭抽屉并打开重启确认框；确认后才启动任务托盘。 */
  const requestRestart = (): void => {
    setOpen(false);
    overlays.requestRestart();
  };

  /** 每行唯一主操作的文案。 */
  const actionLabel = (item: AttentionItem): string => {
    const presentation = attentionPresentation(item.kind, item.status, item.reason);
    if (presentation.action === 'open-health') return pluginT('openHealthDetail');
    if (presentation.action === 'open-residue') return pluginT('viewResidueDiagnostics');
    return pluginT('viewPending');
  };

  const hasError = attention.errors.length > 0;

  return (
    <>
      <Drawer isOpen={open} onOpenChange={setOpen} label={pluginT('title')}>
        <Layout
          header={<DrawerHeader title={pluginT('title')} subtitle={t('description')} onOpenChange={setOpen} />}
          content={
            <LayoutContent>
              <VStack gap={3}>
                {hasError ? <ErrorState error={attention.errors[0]} onRetry={attention.retry} compact /> : null}
                {/* 有错误时显示错误与重试；没有错误且列表为空时才显示空态。 */}
                {!hasError && attention.count === 0 ? (
                  <EmptyState title={t('empty')} description={t('emptyDescription')} icon={<Icon icon={CheckCircle2} size="lg" color="success" />} isCompact />
                ) : null}
                {attention.count > 0 ? (
                  <List edge="flush">
                    {attention.items.map((item) => {
                      const presentation = attentionPresentation(item.kind, item.status, item.reason);
                      const statusLabel = labels.statusLabel(item);
                      return (
                        <ListItem
                          key={item.id}
                          startContent={<Icon icon={presentation.icon} size="sm" color={attentionIconTone(presentation.tone)} />}
                          label={item.pluginId}
                          description={
                            <HStack gap={2} vAlign="center" wrap="wrap">
                              <Text type="supporting" color="secondary">{labels.kindLabel(item.kind)}</Text>
                              {statusLabel.length > 0 ? <StatusLabel label={statusLabel} tone={presentation.tone} /> : null}
                            </HStack>
                          }
                          endContent={
                            <HStack gap={1} vAlign="center" wrap="wrap">
                              {presentation.restartable && overlays.canRestart ? (
                                <Button
                                  label={pluginT('restartNow')}
                                  variant="secondary"
                                  size="sm"
                                  icon={<Icon icon={RotateCcw} size="sm" />}
                                  onClick={requestRestart}
                                />
                              ) : null}
                              <Button
                                label={actionLabel(item)}
                                variant="ghost"
                                size="sm"
                                icon={<Icon icon={ArrowRight} size="sm" />}
                                onClick={() => runAction(item)}
                              />
                            </HStack>
                          }
                        />
                      );
                    })}
                  </List>
                ) : null}
              </VStack>
            </LayoutContent>
          }
          footer={
            <LayoutFooter>
              <Button label={t('openPlugins')} variant="secondary" size="sm" onClick={openPlugins} />
            </LayoutFooter>
          }
        />
      </Drawer>
      {overlays.overlays}
    </>
  );
}
