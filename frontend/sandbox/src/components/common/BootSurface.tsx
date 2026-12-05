'use client';

import { useTranslations } from 'next-intl';
import { Center } from '@astryxdesign/core/Center';
import { Spinner } from '@astryxdesign/core/Spinner';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';

/** 会话恢复期间的加载界面 */
export function BootSurface() {
  const t = useTranslations('common');
  const app = useTranslations('app');
  return (
    <Center width="100%" height="100dvh">
      <VStack gap={3} hAlign="center" align="center">
        <Spinner size="lg" label={t('loading')} />
        <Text type="supporting" color="secondary">
          {app('name')}
        </Text>
      </VStack>
    </Center>
  );
}
