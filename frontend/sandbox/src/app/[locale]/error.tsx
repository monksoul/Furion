'use client';

import { useEffect } from 'react';
import { useTranslations } from 'next-intl';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Center } from '@astryxdesign/core/Center';
import { Heading } from '@astryxdesign/core/Heading';
import { VStack } from '@astryxdesign/core/VStack';

/** 语言段下的错误边界 */
export default function LocaleError({ error, reset }: { error: Error & { digest?: string }; reset: () => void }) {
  const t = useTranslations('errors.server');
  const common = useTranslations('common');
  useEffect(() => {
    console.error('[furion-sandbox] render error', { digest: error.digest, message: error.message });
  }, [error]);
  return (
    <Center width="100%" height="100dvh" padding={4}>
      <VStack gap={3} maxWidth={560} width="100%">
        <Banner
          role="alert"
          status="error"
          title={<Heading level={1}>{t('message')}</Heading>}
          description={t('next')}
        />
        <Button label={common('retry')} variant="primary" onClick={reset} />
      </VStack>
    </Center>
  );
}
