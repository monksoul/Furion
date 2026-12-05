'use client';

import { AlertTriangle } from 'lucide-react';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Icon } from '@astryxdesign/core/Icon';
import { Text } from '@astryxdesign/core/Text';
import { useTranslations } from 'next-intl';
import { Diagnostics } from '@/components/common/Diagnostics';
import { ApiError, errorMessageKey, errorNextStepKey } from '@/lib/errors';

/** 错误状态属性 */
export interface ErrorStateProps {
  /** 捕获到的错误 */
  error: unknown;
  /** 重试回调 */
  onRetry?: () => void;
  /** 重试请求是否进行中 */
  isRetrying?: boolean;
  /** 卡片内使用的紧凑样式 */
  compact?: boolean;
}

/** 错误提示 */
export function ErrorState({ error, onRetry, isRetrying = false, compact = false }: ErrorStateProps) {
  const t = useTranslations();
  const apiError = error instanceof ApiError ? error : null;
  const message = t(errorMessageKey(error));
  const next = t(errorNextStepKey(error));
  return (
    <Banner
      role="alert"
      status="error"
      title={message}
      description={next}
      container={compact ? 'card' : 'section'}
      collapsible={false}
      endContent={
        onRetry !== undefined ? (
          <Button
            label={t('common.retry')}
            variant="secondary"
            size="sm"
            isLoading={isRetrying}
            icon={<Icon icon={AlertTriangle} size="sm" />}
            onClick={onRetry}
          />
        ) : null
      }
    >
      {apiError !== null && apiError.note !== null ? (
        <Text type="supporting" color="secondary">
          {t('common.hostNote')}: {apiError.note}
        </Text>
      ) : null}
      {apiError !== null ? <Diagnostics error={apiError} /> : null}
    </Banner>
  );
}
