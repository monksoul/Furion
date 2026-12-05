'use client';

import { useTranslations } from 'next-intl';
import { HStack } from '@astryxdesign/core/HStack';
import { Link } from '@astryxdesign/core/Link';
import { Text } from '@astryxdesign/core/Text';

/** baiqian 技术支持标识 */
export function BaiqianSupport() {
  const t = useTranslations('auth');

  return (
    <HStack gap={1} vAlign="center">
      <Text type="supporting" color="secondary">
        {t('poweredBy')}
      </Text>
      <Link href="https://baiqian.com" target="_blank" rel="noopener noreferrer" label="baiqian" isStandalone>
        <img src="../../baiqian.svg" alt="" width={51} height={16} draggable={false} decoding="async" />
      </Link>
    </HStack>
  );
}
