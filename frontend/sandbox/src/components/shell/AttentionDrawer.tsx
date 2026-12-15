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

/** 待处理抽屉属性 */
interface AttentionDrawerProps {
  /** 当前语言 */
  locale: AppLocale;
}

/** 待处理抽屉 */
export function AttentionDrawer({ locale }: AttentionDrawerProps) {
  const t = useTranslations('attention');
  const pluginT = useTranslations('plugins.attention');
  const base = useAdminBase(locale);
  const open = useUi((state) => state.attentionOpen);
  const setOpen = useUi((state) => state.setAttentionOpen);
  const account = useSession((state) => state.account);
  const canPlugins = account?.capabilities.pluginsView === true;
  const labels = useAttentionLabels();
  const overlays = useAttentionOverlays(locale);
  const attention = useAttention({
    plugins: canPlugins,
    health: account?.capabilities.healthView === true,
  });

  const openAttention = (): void => {
    setOpen(false);
    goToQueryUrl(consoleHref(base, locale, 'plugins?view=attention'));
  };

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

  const requestRestart = (): void => {
    setOpen(false);
    overlays.requestRestart();
  };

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
                {!hasError && attention.count === 0 ? (
                  <EmptyState
                    title={t('empty')}
                    description={t('emptyDescription')}
                    icon={<Icon icon={CheckCircle2} size="lg" color="success" />}
                    isCompact
                  />
                ) : null}
                {attention.count > 0 ? (
                  <List hasDividers density="compact" edge="flush">
                    {attention.items.map((item) => {
                      const presentation = attentionPresentation(item.kind, item.status, item.reason);
                      const statusLabel = labels.statusLabel(item) || labels.kindLabel(item.kind);
                      return (
                        <ListItem
                          key={item.id}
                          startContent={
                            <Icon icon={presentation.icon} size="sm" color={attentionIconTone(presentation.tone)} />
                          }
                          label={
                            <HStack gap={2} vAlign="center" wrap="wrap">
                              <Text type="code" maxLines={1}>
                                {item.pluginId}
                              </Text>
                              <StatusLabel label={statusLabel} tone={presentation.tone} />
                            </HStack>
                          }
                          description={
                            <VStack gap={2}>
                              <Text type="supporting" color="secondary">
                                {t(presentation.nextStepKey)}
                              </Text>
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
                                  endContent={<Icon icon={ArrowRight} size="sm" />}
                                  onClick={() => runAction(item)}
                                />
                              </HStack>
                            </VStack>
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
            canPlugins && attention.count > 0 ? (
              <LayoutFooter>
                <Button
                  label={t('viewAll')}
                  variant="secondary"
                  size="sm"
                  endContent={<Icon icon={ArrowRight} size="sm" />}
                  onClick={openAttention}
                />
              </LayoutFooter>
            ) : undefined
          }
        />
      </Drawer>
      {overlays.overlays}
    </>
  );
}
