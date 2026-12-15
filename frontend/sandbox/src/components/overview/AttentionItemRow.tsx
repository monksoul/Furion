'use client';

import type { ReactNode } from 'react';
import { useTranslations } from 'next-intl';
import { ArrowRight, RotateCcw } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { ListItem } from '@astryxdesign/core/List';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { consoleHref } from '@/lib/api/base';
import { goToQueryUrl } from '@/lib/query';
import { useAdminBase } from '@/lib/location';
import { useDesktop } from '@/lib/media';
import { useAttentionLabels } from '@/hooks/use-attention';
import type { AttentionOverlays } from '@/hooks/use-attention-overlays';
import { attentionIconTone, attentionPresentation } from '@/lib/attention-presentation';
import type { AttentionItem } from '@/lib/attention-summary';
import { StatusLabel } from '@/components/common/StatusLabel';

/** 单条待处理事项属性 */
export interface AttentionItemRowProps {
  /** 已合并排序的事项 */
  item: AttentionItem;
  /** 当前语言 */
  locale: string;
  /** 共享的弹层与重启动作 */
  overlays: AttentionOverlays;
}

/** 单条待处理事项 */
export function AttentionItemRow({ item, locale, overlays }: AttentionItemRowProps) {
  const attentionT = useTranslations('attention');
  const pluginT = useTranslations('plugins.attention');
  const runtimeT = useTranslations('runtime');
  const labels = useAttentionLabels();
  const base = useAdminBase(locale);
  const desktop = useDesktop();
  const presentation = attentionPresentation(item.kind, item.status, item.reason);
  const statusLabel = labels.statusLabel(item) || labels.kindLabel(item.kind);

  function rowAction(): ReactNode {
    if (presentation.restartable && overlays.canRestart) {
      return (
        <Button
          label={runtimeT('restart')}
          variant="secondary"
          size="sm"
          icon={<Icon icon={RotateCcw} size="sm" />}
          onClick={overlays.requestRestart}
        />
      );
    }
    if (presentation.action === 'open-health') {
      return (
        <Button
          label={pluginT('openHealthDetail')}
          variant="ghost"
          size="sm"
          endContent={<Icon icon={ArrowRight} size="sm" />}
          onClick={() => overlays.openHealth(item.pluginId)}
        />
      );
    }
    if (presentation.action === 'open-residue') {
      return (
        <Button
          label={pluginT('viewResidueDiagnostics')}
          variant="ghost"
          size="sm"
          endContent={<Icon icon={ArrowRight} size="sm" />}
          onClick={() => overlays.openResidue(item.pluginId)}
        />
      );
    }
    return (
      <Button
        label={pluginT('viewPending')}
        variant="ghost"
        size="sm"
        endContent={<Icon icon={ArrowRight} size="sm" />}
        onClick={() => goToQueryUrl(consoleHref(base, locale, 'plugins?view=attention'))}
      />
    );
  }

  return (
    <ListItem
      startContent={<Icon icon={presentation.icon} size="sm" color={attentionIconTone(presentation.tone)} />}
      label={
        <HStack gap={2} vAlign="center" wrap="wrap">
          <Text type="code" maxLines={1}>
            {item.pluginId}
          </Text>
          <StatusLabel label={statusLabel} tone={presentation.tone} />
        </HStack>
      }
      description={
        desktop ? (
          <Text type="supporting" color="secondary">
            {attentionT(presentation.nextStepKey)}
          </Text>
        ) : (
          <VStack gap={1}>
            <Text type="supporting" color="secondary">
              {attentionT(presentation.nextStepKey)}
            </Text>
            <HStack>{rowAction()}</HStack>
          </VStack>
        )
      }
      endContent={desktop ? rowAction() : undefined}
    />
  );
}
