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

/** 单条待处理事项属性。 */
export interface AttentionItemRowProps {
  /** 已合并排序的事项。 */
  item: AttentionItem;
  /** 当前语言。 */
  locale: string;
  /** 共享的弹层与重启动作。 */
  overlays: AttentionOverlays;
}

/**
 * 单条待处理事项
 *
 * 一行给出插件标识、类型、状态与下一步，行尾是唯一的直达动作。
 * 动作是否出现由调用方传入的弹层能力决定；没有权限时不渲染按钮。
 * 窄屏把动作放到说明下方，说明文字不在按钮旁折行。
 */
export function AttentionItemRow({ item, locale, overlays }: AttentionItemRowProps) {
  const attentionT = useTranslations('attention');
  const pluginT = useTranslations('plugins.attention');
  const runtimeT = useTranslations('runtime');
  const labels = useAttentionLabels();
  const base = useAdminBase(locale);
  const desktop = useDesktop();
  const presentation = attentionPresentation(item.kind, item.status, item.reason);
  const statusLabel = labels.statusLabel(item);

  /** 行尾只保留一个直达动作；没有权限时不渲染。 */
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
          <Text type="code" maxLines={1}>{item.pluginId}</Text>
          <Text type="supporting" color="secondary">{labels.kindLabel(item.kind)}</Text>
        </HStack>
      }
      description={
        <VStack as="span" gap={1}>
          {statusLabel.length > 0 ? <Text type="supporting">{statusLabel}</Text> : null}
          <Text type="supporting" color="secondary">{attentionT(presentation.nextStepKey)}</Text>
          {desktop ? null : <HStack>{rowAction()}</HStack>}
        </VStack>
      }
      endContent={desktop ? rowAction() : undefined}
    />
  );
}
