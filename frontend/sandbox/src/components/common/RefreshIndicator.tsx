'use client';

import { HStack } from '@astryxdesign/core/HStack';
import { Spinner } from '@astryxdesign/core/Spinner';
import { Text } from '@astryxdesign/core/Text';
import { useTranslations } from 'next-intl';

/** 刷新进行中的提示 */
export function RefreshIndicator() {
  const t = useTranslations('common');
  return (
    <HStack gap={1} vAlign="center" aria-live="polite">
      <Spinner size="sm" aria-label={t('refreshing')} />
      <Text type="supporting" color="secondary">
        {t('refreshing')}
      </Text>
    </HStack>
  );
}
