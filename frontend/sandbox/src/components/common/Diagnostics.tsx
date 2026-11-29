'use client';

import { HStack } from '@astryxdesign/core/HStack';
import { Text } from '@astryxdesign/core/Text';
import { Code } from '@astryxdesign/core/Code';
import { useTranslations } from 'next-intl';
import { CopyButton } from '@/components/common/CopyButton';
import type { ApiError } from '@/lib/errors';

/** 诊断信息属性。 */
export interface DiagnosticsProps {
  /** 需要复制的接口错误。 */
  error: ApiError;
}

/**
 * 可复制的技术细节
 *
 * 复制内容只含状态码、错误码、追踪号与归一化类型，
 * 不带响应体和消息正文，界面主文案始终保持人话。
 */
export function Diagnostics({ error }: DiagnosticsProps) {
  const t = useTranslations('common');
  const parts = [
    'status=' + (error.status === 0 ? 'network' : String(error.status)),
    'code=' + (error.code ?? 'unknown'),
    'traceId=' + (error.traceId ?? 'none'),
    'kind=' + error.kind
  ];
  return (
    <HStack gap={2} vAlign="center" wrap="wrap">
      {error.code !== null ? <Code>{error.code}</Code> : null}
      {error.traceId !== null ? <Code>trace: {error.traceId}</Code> : null}
      <CopyButton text={parts.join('\n')} label={t('copyDiagnostics')} />
      <Text type="supporting" color="secondary">{t('diagnostics')}</Text>
    </HStack>
  );
}
