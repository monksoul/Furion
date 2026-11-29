'use client';

import { AlertTriangle } from 'lucide-react';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Icon } from '@astryxdesign/core/Icon';
import { Text } from '@astryxdesign/core/Text';
import { useTranslations } from 'next-intl';
import { Diagnostics } from '@/components/common/Diagnostics';
import { ApiError, errorMessageKey, errorNextStepKey } from '@/lib/errors';

/** 错误状态属性。 */
export interface ErrorStateProps {
  /** 捕获到的错误，未知错误按通用网络错误展示。 */
  error: unknown;
  /** 重试回调；省略时不显示重试按钮。 */
  onRetry?: () => void;
  /** 重试请求是否进行中，默认 false。 */
  isRetrying?: boolean;
  /** 紧凑模式，用于卡片内部的局部失败，默认 false。 */
  compact?: boolean;
}

/** 四态错误界面：人话说明、下一步、重试与可复制诊断。 */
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
        <Text type="supporting" color="secondary">{t('common.hostNote')}: {apiError.note}</Text>
      ) : null}
      {apiError !== null ? <Diagnostics error={apiError} /> : null}
    </Banner>
  );
}
