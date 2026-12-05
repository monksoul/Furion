'use client';

import type { ReactNode } from 'react';
import { Badge } from '@astryxdesign/core/Badge';
import { HStack } from '@astryxdesign/core/HStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Section } from '@astryxdesign/core/Section';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';

/** 页面区块属性 */
export interface PageSectionProps {
  /** 区块标题 */
  title: string;
  /** 标题下的一句话描述 */
  description?: string;
  /** 标题旁的数量徽标 */
  count?: number;
  /** 标题右侧动作 */
  action?: ReactNode;
  /** 使用弱化底色区分重点区块 */
  isMuted?: boolean;
  /** 区块正文 */
  children: ReactNode;
}

/** 页面区块 */
export function PageSection({ title, description, count, action, isMuted = false, children }: PageSectionProps) {
  return (
    <Section variant={isMuted ? 'muted' : 'transparent'} padding={4}>
      <VStack gap={3}>
        <HStack gap={3} justify="between" vAlign="start" wrap="wrap" width="100%">
          <VStack gap={1}>
            <HStack gap={2} vAlign="center" wrap="wrap">
              <Heading level={2}>{title}</Heading>
              {count !== undefined ? <Badge variant={count > 0 ? 'warning' : 'success'} label={String(count)} /> : null}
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
