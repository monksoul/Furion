'use client';

import type { ReactNode } from 'react';
import { Badge } from '@astryxdesign/core/Badge';
import { HStack } from '@astryxdesign/core/HStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Section } from '@astryxdesign/core/Section';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';

/** 详情分区属性 */
export interface PluginDetailCardProps {
  /** 分区标题 */
  title: string;
  /** 标题下的一句话 */
  description?: string;
  /** 标题右侧的数量徽标 */
  count?: number;
  /** 标题行右侧的操作 */
  action?: ReactNode;
  /** 分区正文 */
  children: ReactNode;
}

/** 详情分区 */
export function PluginDetailCard({ title, description, count, action, children }: PluginDetailCardProps) {
  return (
    <Section variant="transparent" padding={4}>
      <VStack gap={3}>
        <HStack gap={2} justify="between" vAlign="start" wrap="wrap">
          <VStack gap={0.5}>
            <HStack gap={2} vAlign="center" wrap="wrap">
              <Heading level={3} accessibilityLevel={2}>
                {title}
              </Heading>
              {count !== undefined ? <Badge variant="neutral" label={String(count)} /> : null}
            </HStack>
            {description !== undefined ? (
              <Text type="supporting" color="secondary">
                {description}
              </Text>
            ) : null}
          </VStack>
          {action}
        </HStack>
        {children}
      </VStack>
    </Section>
  );
}
