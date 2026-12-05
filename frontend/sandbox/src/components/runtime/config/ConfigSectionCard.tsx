'use client';

import { useTranslations } from 'next-intl';
import { Heading } from '@astryxdesign/core/Heading';
import { HStack } from '@astryxdesign/core/HStack';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import type { SettingsEntry } from '@/lib/api/schemas';
import type { ConfigRow } from '@/components/runtime/config/config-model';
import { ConfigList } from '@/components/runtime/config/ConfigList';

/** 配置分组属性 */
export interface ConfigSectionCardProps {
  /** 分组名 */
  section: string;
  /** 该组的表格行 */
  rows: ConfigRow[];
  /** 是否桌面宽度 */
  desktop: boolean;
  /** 是否有写入权限 */
  canManage: boolean;
  /** 打开写入对话框 */
  onEdit: (entry: SettingsEntry) => void;
}

/** 单个配置节 */
export function ConfigSectionCard({ section, rows, desktop, canManage, onEdit }: ConfigSectionCardProps) {
  const t = useTranslations('runtime');
  return (
    <VStack gap={3} width="100%">
      <HStack gap={2} vAlign="center" wrap="wrap">
        <Heading level={3} accessibilityLevel={2}>
          {section}
        </Heading>
        <Text type="supporting" color="secondary">
          {t('sectionEntryCount', { count: rows.length })}
        </Text>
      </HStack>
      <ConfigList rows={rows} desktop={desktop} canManage={canManage} onEdit={onEdit} />
    </VStack>
  );
}
