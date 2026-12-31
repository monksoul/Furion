import { describe, expect, it } from 'vitest';
import {
  ApiError,
  bareErrorCode,
  describeError,
  errorCodeMessageKey,
  errorCodeNextStepKey,
  errorMessageKey,
  errorNextStepKey,
  MAX_RETRIES,
  parseRetryAfter,
  retryDelayFor,
} from '@/lib/errors';

describe('错误归一化', () => {
  it('区分 403、404 与会话失效', () => {
    const forbidden = new ApiError({ status: 403, code: 'forbidden', message: 'Forbidden' });
    expect(forbidden.isForbidden).toBe(true);
    expect(errorMessageKey(forbidden)).toBe('errors.forbidden.message');
    expect(errorNextStepKey(forbidden)).toBe('errors.forbidden.next');

    const missing = new ApiError({ status: 404, code: 'missing', message: 'Missing' });
    expect(missing.isNotFound).toBe(true);
    expect(errorMessageKey(missing)).toBe('errors.notFound.message');

    const expired = new ApiError({ status: 401, code: 'console.session_expired', message: 'Expired' });
    expect(expired.isSessionExpired).toBe(true);
    expect(errorMessageKey(expired)).toBe('errors.sessionExpired.message');
    expect(errorNextStepKey(expired)).toBe('errors.sessionExpired.next');
    expect(errorNextStepKey(new ApiError({ status: 401, code: 'unknown', message: 'Unauthorized' }))).toBe(
      'errors.unauthorized.next',
    );
    const gate = new ApiError({ status: 401, code: 'authentication.gate_timeout', message: 'Gate timeout' });
    expect(errorMessageKey(gate)).toBe('errors.authGate.message');
    expect(errorNextStepKey(gate)).toBe('errors.authGate.next');
  });

  it('保留错误码与追踪标识', () => {
    const error = new ApiError({ status: 500, code: 'plugin.failed', traceId: 'trace-1', message: 'Boom' });
    expect(describeError(error)).toEqual({
      status: 500,
      code: 'plugin.failed',
      traceId: 'trace-1',
      message: 'Boom',
      kind: 'unknown',
    });
    expect(errorMessageKey(error)).toBe('errors.server.message');
  });

  it('未知抛出值按未知错误处理', () => {
    expect(describeError('boom').status).toBeNull();
    expect(errorMessageKey('boom')).toBe('errors.unknown.message');
    expect(errorNextStepKey('boom')).toBe('errors.unknown.next');
  });
});

describe('生命周期错误码映射', () => {
  it('依赖阻塞与进程重复启动映射到专用文案', () => {
    const blocked = new ApiError({ status: 400, code: 'plugin.dependency.blocked_by', message: 'blocked' });
    expect(errorMessageKey(blocked)).toBe('errors.dependencyBlocked.message');
    expect(errorNextStepKey(blocked)).toBe('errors.dependencyBlocked.next');

    const running = new ApiError({ status: 409, code: 'plugin.process_already_running', message: 'running' });
    expect(errorMessageKey(running)).toBe('errors.processAlreadyRunning.message');
    expect(errorNextStepKey(running)).toBe('errors.processAlreadyRunning.next');
  });

  it('安装态、降级与系统插件错误映射到专用文案', () => {
    expect(errorMessageKey(new ApiError({ status: 409, code: 'plugin.already_installed', message: 'x' }))).toBe(
      'errors.alreadyInstalled.message',
    );
    expect(errorMessageKey(new ApiError({ status: 400, code: 'plugin.downgrade_denied', message: 'x' }))).toBe(
      'errors.downgradeDenied.message',
    );
    expect(errorMessageKey(new ApiError({ status: 403, code: 'plugin.system_protected', message: 'x' }))).toBe(
      'errors.systemProtected.message',
    );
  });
});

describe('身份自助改密错误码', () => {
  it('并发冲突与存储写入失败映射到专用文案', () => {
    const concurrent = new ApiError({
      status: 409,
      code: 'furion-identity.user.concurrent_update',
      message: 'conflict',
    });
    expect(errorMessageKey(concurrent)).toBe('errors.concurrentUpdate.message');
    expect(errorNextStepKey(concurrent)).toBe('errors.concurrentUpdate.next');

    const store = new ApiError({ status: 500, code: 'user.store_write_failed', message: 'failed' });
    expect(errorMessageKey(store)).toBe('errors.storeWriteFailed.message');
    expect(errorNextStepKey(store)).toBe('errors.storeWriteFailed.next');
  });
});

describe('新增协作契约错误码', () => {
  it('隔离态插件映射为需先重启宿主的专用文案', () => {
    const error = new ApiError({ status: 400, code: 'plugin.activation_quarantined', message: 'quarantined' });
    expect(errorMessageKey(error)).toBe('errors.activationQuarantined.message');
    expect(errorNextStepKey(error)).toBe('errors.activationQuarantined.next');
  });

  it('待重启码同样要求先重启宿主', () => {
    const error = new ApiError({ status: 400, code: 'plugin.reload_pending_restart', message: 'pending' });
    expect(errorMessageKey(error)).toBe('errors.pendingRestart.message');
    expect(errorNextStepKey(error)).toBe('errors.pendingRestart.next');
  });

  it('授权策略缺失与跨插件歧义都有专用文案', () => {
    expect(
      errorMessageKey(
        new ApiError({ status: 400, code: 'plugin.controller.authorization_policy_missing', message: 'x' }),
      ),
    ).toBe('errors.authorizationPolicyMissing.message');
    expect(errorNextStepKey(new ApiError({ status: 400, code: 'plugin.cross_plugin_ambiguous', message: 'x' }))).toBe(
      'errors.crossPluginAmbiguous.next',
    );
  });

  it('配置写入的两个新码映射为专用文案', () => {
    const invalid = new ApiError({ status: 400, code: 'configuration.invalid_key', message: 'bad key' });
    expect(errorMessageKey(invalid)).toBe('errors.configInvalidKey.message');
    expect(errorNextStepKey(invalid)).toBe('errors.configInvalidKey.next');

    const protectedKey = new ApiError({ status: 400, code: 'configuration.protected_key', message: 'protected' });
    expect(errorMessageKey(protectedKey)).toBe('errors.configProtectedKey.message');
    expect(errorNextStepKey(protectedKey)).toBe('errors.configProtectedKey.next');

    const unavailable = new ApiError({ status: 503, code: 'configuration.unavailable', message: 'down' });
    expect(errorMessageKey(unavailable)).toBe('errors.configUnavailable.message');
  });

  it('包签名、未签名包与进程环境注入都有专用文案', () => {
    const signature = new ApiError({ status: 400, code: 'plugin.package.signature_invalid', message: 'bad signature' });
    expect(errorMessageKey(signature)).toBe('errors.signatureInvalid.message');
    expect(errorNextStepKey(signature)).toBe('errors.signatureInvalid.next');

    const unsigned = new ApiError({ status: 409, code: 'plugin.trust_unsigned', message: 'unsigned' });
    expect(errorMessageKey(unsigned)).toBe('errors.unsignedPackage.message');

    const environment = new ApiError({
      status: 400,
      code: 'plugin.process_environment_forbidden',
      message: 'LD_PRELOAD',
    });
    expect(errorMessageKey(environment)).toBe('errors.forbiddenEnvironment.message');
    expect(errorNextStepKey(environment)).toBe('errors.forbiddenEnvironment.next');
  });
  it('带插件前缀的码也能剥离并映射', () => {
    const error = new ApiError({ status: 400, code: 'furion-sandbox.plugin.cross_plugin_ambiguous', message: 'x' });
    expect(errorMessageKey(error)).toBe('errors.crossPluginAmbiguous.message');
  });

  it('插件包源错误码映射到专用文案', () => {
    const unreachable = new ApiError({ status: 400, code: 'plugin.feed.unreachable', message: 'down' });
    expect(errorMessageKey(unreachable)).toBe('errors.feedUnreachable.message');
    expect(errorNextStepKey(unreachable)).toBe('errors.feedUnreachable.next');
    expect(errorCodeMessageKey('plugin.feed.invalid_source')).toBe('errors.invalidRequest.message');
    expect(errorCodeMessageKey('plugin.feed.source_not_found')).toBe('errors.notFound.message');
    expect(errorCodeMessageKey('plugin.feed.protocol_invalid')).toBe('errors.feedProtocolInvalid.message');
    expect(errorCodeMessageKey('plugin.feed.package_not_found')).toBe('errors.feedPackageNotFound.message');
    expect(errorCodeMessageKey('plugin.feed.package_invalid')).toBe('errors.feedPackageInvalid.message');
  });

  it('打包工具错误码映射到专用文案', () => {
    expect(errorCodeMessageKey('plugin.io.access_denied')).toBe('errors.packageAccessDenied.message');
    expect(errorCodeNextStepKey('plugin.io.access_denied')).toBe('errors.packageAccessDenied.next');
    expect(errorCodeMessageKey('plugin.io.output_overwrites_source')).toBe('errors.packageOutputConflict.message');
    expect(errorCodeNextStepKey('plugin.io.output_overwrites_source')).toBe('errors.packageOutputConflict.next');
    expect(errorCodeMessageKey('plugin.io.source_not_found')).toBe('errors.packageSourceNotFound.message');
    expect(errorCodeMessageKey('plugin.signing_key_conflict')).toBe('errors.signingKeyConflict.message');
    expect(errorCodeMessageKey('plugin.signing_key_missing')).toBe('errors.signingKeyMissing.message');
    expect(errorCodeNextStepKey('plugin.signing_key_missing')).toBe('errors.signingKeyMissing.next');
    expect(errorCodeMessageKey('plugin.signing_key_invalid')).toBe('errors.signingKeyInvalid.message');
    expect(errorCodeMessageKey('plugin.signing_key_not_found')).toBe('errors.signingKeyNotFound.message');
  });
});

describe('错误码前缀归一化', () => {
  it('平台码按原样查表，不剥离任何前缀', () => {
    expect(errorCodeMessageKey('plugin.activation_quarantined')).toBe('errors.activationQuarantined.message');
    expect(errorCodeMessageKey('plugin.controller.authorization_policy_missing')).toBe(
      'errors.authorizationPolicyMissing.message',
    );
    expect(errorCodeMessageKey('plugin.dependency.blocked_by')).toBe('errors.dependencyBlocked.message');
    expect(errorCodeMessageKey('configuration.protected_key')).toBe('errors.configProtectedKey.message');
    expect(errorCodeNextStepKey('configuration.unavailable')).toBe('errors.configUnavailable.next');
    expect(errorCodeMessageKey('authentication.forbidden')).toBe('errors.forbidden.message');
    expect(errorCodeMessageKey('authentication.unknown_code')).toBeNull();
  });

  it('插件域码按首段之后的短码命中映射', () => {
    expect(errorCodeMessageKey('furion-identity.user.password_policy')).toBe('errors.passwordPolicy.message');
    expect(errorCodeNextStepKey('furion-identity.user.password_policy')).toBe('errors.passwordPolicy.next');
    expect(errorCodeMessageKey('acme.user.password_policy')).toBe('errors.passwordPolicy.message');
    expect(errorCodeNextStepKey('acme.user.password_policy')).toBe('errors.passwordPolicy.next');
    expect(bareErrorCode('acme.user.password_policy')).toBe('user.password_policy');
    expect(bareErrorCode('furion-sandbox.plugin.cross_plugin_ambiguous')).toBe('plugin.cross_plugin_ambiguous');
    expect(bareErrorCode('plugin.already_installed')).toBe('plugin.already_installed');
    expect(bareErrorCode(null)).toBeNull();
  });

  it('身份域与宿主机制业务码映射到专用文案', () => {
    expect(errorCodeMessageKey('furion-identity.user.last_admin_guard')).toBe('errors.lastAdminGuard.message');
    expect(errorCodeNextStepKey('furion-identity.role.permissions_protected')).toBe(
      'errors.rolePermissionsProtected.next',
    );
    expect(errorCodeMessageKey('furion-identity.tenant.forbidden')).toBe('errors.tenantForbidden.message');
    expect(errorCodeMessageKey('host.restart_handover_committed')).toBe('errors.restartHandoverCommitted.message');
    expect(errorCodeMessageKey('host.garbage_collection_in_progress')).toBe('errors.gcInProgress.message');
    expect(errorCodeNextStepKey('host.garbage_collection_in_progress')).toBe('errors.gcInProgress.next');
    expect(bareErrorCode('host.garbage_collection_in_progress')).toBe('host.garbage_collection_in_progress');
    expect(errorCodeMessageKey('plugin.reserved_identity_overridden')).toBe(
      'errors.reservedIdentityOverridden.message',
    );
  });

  it('未知码返回 null，由调用方按状态码与 traceId 回退', () => {
    expect(errorCodeMessageKey('acme.unknown_code')).toBeNull();
    expect(errorCodeNextStepKey('acme.unknown_code')).toBeNull();
    expect(errorCodeMessageKey('furion-sandbox.unknown_code')).toBeNull();
    expect(errorCodeMessageKey('identity.rate_limited')).toBeNull();
    expect(errorCodeMessageKey(null)).toBeNull();
    expect(errorCodeNextStepKey(null)).toBeNull();
  });
});

describe('Retry-After 解析与重试策略', () => {
  it('解析 delta-seconds 与 HTTP-date', () => {
    expect(parseRetryAfter('120')).toBe(120_000);
    expect(parseRetryAfter('0')).toBe(0);
    expect(parseRetryAfter(null)).toBeNull();
    expect(parseRetryAfter('')).toBeNull();
    expect(parseRetryAfter('soon')).toBeNull();
    const now = Date.parse('2026-01-01T00:00:00Z');
    expect(parseRetryAfter('Thu, 01 Jan 2026 00:00:10 GMT', now)).toBe(10_000);
    expect(parseRetryAfter('Thu, 01 Jan 2026 00:00:00 GMT', now)).toBe(0);
    expect(parseRetryAfter('Thu, 01 Jan 2025 00:00:00 GMT', now)).toBe(0);
  });

  it('429 优先使用响应头 Retry-After，否则保守等待', () => {
    const withHeader = new ApiError({ status: 429, code: 'rate_limited', message: 'slow', retryAfterMs: 1500 });
    expect(retryDelayFor(withHeader, 0)).toBe(1500);
    const withoutHeader = new ApiError({ status: 429, code: 'rate_limited', message: 'slow' });
    expect(retryDelayFor(withoutHeader, 0)).toBe(5000);
  });

  it('5xx 与网络失败按 1s、2s 指数退避且最多两次', () => {
    const server = new ApiError({ status: 503, code: 'unavailable', message: 'down' });
    expect(retryDelayFor(server, 0)).toBe(1000);
    expect(retryDelayFor(server, 1)).toBe(2000);
    expect(retryDelayFor(server, MAX_RETRIES)).toBeNull();

    const network = new ApiError({ status: 0, kind: 'network', message: 'offline' });
    expect(retryDelayFor(network, 0)).toBe(1000);
    expect(retryDelayFor(network, 1)).toBe(2000);
  });

  it('客户端错误、契约不匹配与主动取消不重试', () => {
    for (const status of [400, 401, 403, 404, 409, 413, 422]) {
      expect(retryDelayFor(new ApiError({ status, message: 'no' }), 0)).toBeNull();
    }
    expect(retryDelayFor(new ApiError({ status: 0, kind: 'schema', message: 'mismatch' }), 0)).toBeNull();
    expect(retryDelayFor(new ApiError({ status: 0, kind: 'aborted', message: 'aborted' }), 0)).toBeNull();
  });
});

describe('请求超时分类', () => {
  it('超时使用专用文案与下一步', () => {
    const timeout = new ApiError({ status: 0, kind: 'timeout', code: 'console.timeout', message: 'timed out' });
    expect(errorMessageKey(timeout)).toBe('errors.timeout.message');
    expect(errorNextStepKey(timeout)).toBe('errors.timeout.next');
  });

  it('超时保留可重试语义', () => {
    const timeout = new ApiError({ status: 0, kind: 'timeout', message: 'timed out' });
    expect(retryDelayFor(timeout, 0)).toBe(1000);
    expect(retryDelayFor(timeout, 1)).toBe(2000);
  });
});
