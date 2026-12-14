'use client';

import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useTranslations } from 'next-intl';
import { LogIn } from 'lucide-react';
import { AppShell } from '@astryxdesign/core/AppShell';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { Center } from '@astryxdesign/core/Center';
import { HStack } from '@astryxdesign/core/HStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Icon } from '@astryxdesign/core/Icon';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { apiRequest } from '@/lib/api/client';
import { LoginResponseSchema } from '@/lib/api/schemas';
import { consoleHref, resolveAdminBase } from '@/lib/api/base';
import { applyTokens } from '@/lib/auth/session';
import { bootSession } from '@/lib/auth/boot';
import { ApiError } from '@/lib/errors';
import { useAdminBase } from '@/lib/location';
import { useQueryParams, withQuery } from '@/lib/query';
import { BrandMark } from '@/components/common/BrandMark';
import { LoadingSection } from '@/components/common/LoadingSection';
import { replaceLocation } from '@/components/account/navigation';
import { loginErrorMessage, safeReturnTo } from '@/components/account/login-model';

/** 外部登录回调页属性 */
export interface ExternalLoginCallbackViewProps {
  /** 当前语言 */
  locale: string;
}

/** 外部登录完成所需的回调参数 */
interface CallbackRequest {
  /** 认证方式插件标识 */
  provider: string;
  /** 一次性完成码 */
  code: string;
  /** 登录成功后的站内目标 */
  returnTo: string;
  /** 控制台挂载基地址 */
  base: string;
}

/** 外部登录回调页 */
export function ExternalLoginCallbackView({ locale }: ExternalLoginCallbackViewProps) {
  const t = useTranslations();
  const params = useQueryParams();
  const base = useAdminBase(locale);
  const [request, setRequest] = useState<CallbackRequest | null>(null);
  const [phase, setPhase] = useState<'working' | 'failed' | 'missing'>('working');
  const [error, setError] = useState<unknown>(null);
  const started = useRef(false);

  const complete = useCallback(async (current: CallbackRequest): Promise<void> => {
    setPhase('working');
    setError(null);
    try {
      const raw = await apiRequest<unknown>('auth/' + encodeURIComponent(current.provider) + '/exchange', {
        method: 'POST',
        anonymous: true,
        retryAuth: false,
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ code: current.code }),
      });
      const parsed = LoginResponseSchema.safeParse(raw);
      if (!parsed.success) {
        setError(
          new ApiError({
            status: 0,
            code: 'console.schema_mismatch',
            message: 'Login response mismatch',
            kind: 'schema',
          }),
        );
        setPhase('failed');
        return;
      }
      applyTokens(parsed.data.tokens, current.provider);
      await bootSession(true);
      replaceLocation(current.returnTo);
    } catch (cause) {
      setError(cause);
      setPhase('failed');
    }
  }, []);

  useEffect(() => {
    if (started.current) return;
    started.current = true;
    const currentBase = resolveAdminBase(window.location.pathname, locale);
    const query = window.location.search.length > 0 ? new URLSearchParams(window.location.search) : params;
    const current: CallbackRequest = {
      provider: query.get('provider') ?? '',
      code: query.get('code') ?? '',
      returnTo: safeReturnTo(query.get('returnTo'), currentBase, locale),
      base: currentBase,
    };
    window.history.replaceState(window.history.state, '', window.location.pathname);
    setRequest(current);
    if (current.provider.length === 0 || current.code.length === 0) {
      setPhase('missing');
      return;
    }
    void complete(current);
  }, [complete, locale, params]);

  const targetReturnTo = useMemo(
    () => request?.returnTo ?? safeReturnTo(params.get('returnTo'), base, locale),
    [base, locale, params, request],
  );
  const targetBase = request?.base ?? base;
  const signInHref = consoleHref(targetBase, locale, withQuery('login', { returnTo: targetReturnTo }));

  return (
    <AppShell variant="wash">
      <Center axis="both" minHeight="100dvh" padding={5} width="100%">
        <VStack gap={4} width="100%" maxWidth={440} hAlign="center">
          <BrandMark size={40} />
          <Card width="100%" elevation="low">
            <VStack gap={4} padding={5}>
              <Heading level={1}>{t('auth.callbackTitle')}</Heading>
              {phase === 'working' ? (
                <VStack gap={3} aria-busy="true">
                  <Text type="supporting">{t('auth.callbackProcessing')}</Text>
                  <LoadingSection rows={2} compact />
                </VStack>
              ) : (
                <VStack gap={4}>
                  <Banner
                    role="alert"
                    status="error"
                    title={t('auth.callbackFailedTitle')}
                    description={phase === 'missing' ? t('auth.callbackMissing') : loginErrorMessage(error, t)}
                    container="card"
                    collapsible={false}
                  />
                  <HStack gap={2} wrap="wrap">
                    {phase === 'failed' &&
                    request !== null &&
                    request.provider.length > 0 &&
                    request.code.length > 0 ? (
                      <Button
                        type="button"
                        variant="primary"
                        label={t('auth.callbackRetry')}
                        icon={<Icon icon={LogIn} size="sm" />}
                        onClick={() => void complete(request)}
                      />
                    ) : null}
                    <Button
                      type="button"
                      variant="secondary"
                      label={t('auth.backToSignIn')}
                      onClick={() => replaceLocation(signInHref)}
                    />
                  </HStack>
                </VStack>
              )}
            </VStack>
          </Card>
        </VStack>
      </Center>
    </AppShell>
  );
}
