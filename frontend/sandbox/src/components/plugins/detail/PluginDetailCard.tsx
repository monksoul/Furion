'use client';

import type { ReactNode } from 'react';
import { Card } from '@astryxdesign/core/Card';
import { HStack } from '@astryxdesign/core/HStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';

/** 详情分区卡片属性。 */
export interface PluginDetailCardProps {
  /** 分区标题。 */
  title: string;
  /** 标题下的一句话说明。 */
  description?: string;
  /** 标题行右侧的操作。 */
  action?: ReactNode;
  /** 分区正文。 */
  children: ReactNode;
}

/** 详情分区卡片：标题、说明、右侧操作与正文。 */
export function PluginDetailCard({ title, description, action, children }: PluginDetailCardProps) {
  return (
    <Card padding={5}>
      <VStack gap={3}>
        <HStack gap={2} justify="between" vAlign="start" wrap="wrap">
          <VStack gap={0.5}>
            <Heading level={2}>{title}</Heading>
            {description !== undefined ? <Text type="supporting" color="secondary">{description}</Text> : null}
          </VStack>
          {action}
        </HStack>
        {children}
      </VStack>
    </Card>
  );
}
