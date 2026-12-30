'use client';

import { useTranslations } from 'next-intl';
import { Banner } from '@astryxdesign/core/Banner';
import { ErrorState } from '@/components/common/ErrorState';
import { ApiError } from '@/lib/errors';

/** 脚本保存错误属性 */
export interface ScriptSaveErrorProps {
  /** 保存失败的原因 */
  error: unknown;
}

/** 脚本保存错误 */
export function ScriptSaveError({ error }: ScriptSaveErrorProps) {
  const runtime = useTranslations('runtime');
  const notApplied = error instanceof ApiError && (error.status === 503 || error.code === 'configuration.unavailable');
  if (notApplied) {
    return (
      <Banner
        role="alert"
        status="error"
        title={runtime('writeNotApplied')}
        description={runtime('writeNotAppliedDescription')}
        collapsible={false}
      />
    );
  }
  return <ErrorState error={error} compact />;
}
