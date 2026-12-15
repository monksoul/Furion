'use client';

import { useTranslations } from 'next-intl';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/HStack';
import { Section } from '@astryxdesign/core/Section';
import { Spinner } from '@astryxdesign/core/Spinner';
import { checkTaskFollowUpNow, isTaskFollowUpVisible } from '@/features/tasks/task-follow-up';
import { useTasks } from '@/stores/tasks';

/** 插件后台确认条属性 */
export interface PluginOperationStatusProps {
  /** 插件标识 */
  pluginId: string;
}

/** 插件后台确认条 */
export function PluginOperationStatus({ pluginId }: PluginOperationStatusProps) {
  const t = useTranslations('plugins');
  const tasks = useTasks((state) => state.tasks);
  const task = tasks.find((candidate) => candidate.targetId === pluginId && isTaskFollowUpVisible(candidate));
  if (task === undefined) return null;
  return (
    <Section variant="transparent" padding={4}>
      <Banner
        status="info"
        title={t('followUpTitle')}
        description={t('followUpDescription')}
        endContent={
          <HStack gap={2} vAlign="center">
            <Spinner size="sm" aria-label={t('followUpChecking')} />
            <Button
              label={t('followUpRefresh')}
              variant="ghost"
              size="sm"
              onClick={() => void checkTaskFollowUpNow()}
            />
          </HStack>
        }
      />
    </Section>
  );
}
