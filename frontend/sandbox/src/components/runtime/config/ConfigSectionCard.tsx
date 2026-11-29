'use client';

import { useTranslations } from 'next-intl';
import { Card } from '@astryxdesign/core/Card';
import { Heading } from '@astryxdesign/core/Heading';
import { HStack } from '@astryxdesign/core/HStack';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import type { SettingsEntry } from '@/lib/api/schemas';
import type { ConfigRow } from '@/components/runtime/config/config-model';
import { ConfigList } from '@/components/runtime/config/ConfigList';

/** 配置分组卡片属性。 */
export interface ConfigSectionCardProps {
  /** 分组名，取配置键的顶层节。 */
  section: string;
  /** 该组的表格行。 */
  rows: ConfigRow[];
  /** 是否桌面宽度。 */
  desktop: boolean;
  /** 是否具备写入权限。 */
  canManage: boolean;
  /** 打开写入对话框。 */
  onEdit: (entry: SettingsEntry) => void;
}

/**
 * 单个配置节的分组卡片
 *
 * 组标题给出节名与条目数，组内沿用表格/列表降级；一张卡片只放一个节，
 * 长配置页可以按节定位与折叠阅读。
 *
 * @param props 节名、行数据、宽度形态与写入回调
 */
export function ConfigSectionCard({ section, rows, desktop, canManage, onEdit }: ConfigSectionCardProps) {
  const t = useTranslations('runtime');
  return (
    <Card padding={desktop ? 5 : 4}>
      <VStack gap={3} width="100%">
        <HStack gap={2} vAlign="center" justify="between" wrap="wrap">
          <Heading level={3} accessibilityLevel={2}>{section}</Heading>
          <Text type="supporting" color="secondary">{t('sectionEntryCount', { count: rows.length })}</Text>
        </HStack>
        <ConfigList rows={rows} desktop={desktop} canManage={canManage} onEdit={onEdit} />
      </VStack>
    </Card>
  );
}
