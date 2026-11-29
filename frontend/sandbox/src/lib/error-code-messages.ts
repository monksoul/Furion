/**
 * 稳定错误码到文案键的映射
 *
 * 只做纯映射，不依赖 ApiError；错误对象由 errors.ts 归一化后调用这里。
 * 表键使用短码：平台码形如 `plugin.*`/`configuration.*`，插件域短码形如 `user.*`。
 */

/** 平台错误码的首段；这些首段的码按原样查表，不做插件标识剥离。 */
const PLATFORM_CODE_DOMAINS: readonly string[] = [
  'plugin',
  'authentication',
  'configuration',
  'route',
  'endpoint',
  'request'
];

/** 单个错误码对应的主文案与下一步文案键。 */
interface ErrorCodeKeys {
  message: string;
  next: string;
}

/**
 * 错误码到文案键的映射表。
 *
 * 注意：未知码不要进表，调用方会回退为“状态码 + traceId”；
 * 新增码时主文案与下一步键要同时给出。
 */
const ERROR_CODE_KEYS: Readonly<Record<string, ErrorCodeKeys>> = {
  'plugin.developer_source_not_manageable': { message: 'errors.developerSource.message', next: 'errors.developerSource.next' },
  'plugin.dependency.blocked_by': { message: 'errors.dependencyBlocked.message', next: 'errors.dependencyBlocked.next' },
  'plugin.process_already_running': { message: 'errors.processAlreadyRunning.message', next: 'errors.processAlreadyRunning.next' },
  'plugin.already_installed': { message: 'errors.alreadyInstalled.message', next: 'errors.alreadyInstalled.next' },
  'plugin.downgrade_denied': { message: 'errors.downgradeDenied.message', next: 'errors.downgradeDenied.next' },
  'plugin.system_protected': { message: 'errors.systemProtected.message', next: 'errors.systemProtected.next' },
  'plugin.package.signature_invalid': { message: 'errors.signatureInvalid.message', next: 'errors.signatureInvalid.next' },
  'plugin.trust_unsigned': { message: 'errors.unsignedPackage.message', next: 'errors.unsignedPackage.next' },
  'plugin.process_environment_forbidden': { message: 'errors.forbiddenEnvironment.message', next: 'errors.forbiddenEnvironment.next' },
  'plugin.activation_quarantined': { message: 'errors.activationQuarantined.message', next: 'errors.activationQuarantined.next' },
  'plugin.controller.authorization_policy_missing': { message: 'errors.authorizationPolicyMissing.message', next: 'errors.authorizationPolicyMissing.next' },
  'plugin.cross_plugin_ambiguous': { message: 'errors.crossPluginAmbiguous.message', next: 'errors.crossPluginAmbiguous.next' },
  'plugin.reload_pending_restart': { message: 'errors.pendingRestart.message', next: 'errors.pendingRestart.next' },
  'plugin.enable_pending_restart': { message: 'errors.pendingRestart.message', next: 'errors.pendingRestart.next' },
  'plugin.watchdog_timeout': { message: 'errors.watchdogTimeout.message', next: 'errors.watchdogTimeout.next' },
  'plugin.activation_failed': { message: 'errors.activationFailed.message', next: 'errors.activationFailed.next' },
  'plugin.reload_failed': { message: 'errors.reloadFailed.message', next: 'errors.reloadFailed.next' },
  'plugin.unload_residue': { message: 'errors.unloadResidue.message', next: 'errors.unloadResidue.next' },
  'plugin.cleanup_abandoned': { message: 'errors.cleanupAbandoned.message', next: 'errors.cleanupAbandoned.next' },
  'plugin.watchdog_abandoned': { message: 'errors.watchdogAbandoned.message', next: 'errors.watchdogAbandoned.next' },
  'plugin.unhandled_exception': { message: 'errors.unhandledException.message', next: 'errors.unhandledException.next' },
  'configuration.invalid_key': { message: 'errors.configInvalidKey.message', next: 'errors.configInvalidKey.next' },
  'configuration.invalid_request': { message: 'errors.invalidRequest.message', next: 'errors.invalidRequest.next' },
  'configuration.protected_key': { message: 'errors.configProtectedKey.message', next: 'errors.configProtectedKey.next' },
  'configuration.unavailable': { message: 'errors.configUnavailable.message', next: 'errors.configUnavailable.next' },
  'user.claims_exceeded': { message: 'errors.invalidRequest.message', next: 'errors.invalidRequest.next' },
  'user.validation_failed': { message: 'errors.invalidRequest.message', next: 'errors.invalidRequest.next' },
  'user.current_password_incorrect': { message: 'errors.currentPassword.message', next: 'errors.currentPassword.next' },
  'user.password_policy': { message: 'errors.passwordPolicy.message', next: 'errors.passwordPolicy.next' }
};

/**
 * 返回错误码的查表候选，按优先级排列。
 *
 * 平台码只保留原样；插件域码先取首段之后的短码，再退回完整码，
 * `provider.user.password_policy`、`acme.user.password_policy`
 * 与直接上报的 `user.password_policy` 都命中同一条映射。
 *
 * @param code 非空错误码
 * @returns 依次参与查表的错误码
 */
function codeCandidates(code: string): string[] {
  const separator = code.indexOf('.');
  if (separator <= 0) return [code];
  const domain = code.slice(0, separator);
  if (PLATFORM_CODE_DOMAINS.includes(domain)) return [code];
  const shortCode = code.slice(separator + 1);
  return shortCode.length > 0 && shortCode !== code ? [shortCode, code] : [code];
}

/**
 * 归一化错误码：平台码原样返回，插件域码返回首段之后的短码。
 *
 * 仅用于需要比较短码的调用方；映射文案请用 {@link errorCodeMessageKey}。
 *
 * @param code 原始错误码，可为 null
 * @returns 归一化后的错误码；入参为 null 时返回 null
 */
export function bareErrorCode(code: string | null): string | null {
  if (code === null) return null;
  return codeCandidates(code)[0] ?? null;
}

/**
 * 按候选顺序在映射表里取第一个命中的键组。
 *
 * @param code 原始错误码，可为 null
 * @returns 命中的文案键组；没有专用映射时返回 null
 */
function lookupErrorCode(code: string | null): ErrorCodeKeys | null {
  if (code === null) return null;
  for (const candidate of codeCandidates(code)) {
    const keys = ERROR_CODE_KEYS[candidate];
    if (keys !== undefined) return keys;
  }
  return null;
}

/**
 * 按稳定错误码映射主文案翻译键。
 *
 * @param code 原始错误码，可为 null
 * @returns 主文案翻译键；没有专用映射时返回 null，由调用方按状态码回退
 */
export function errorCodeMessageKey(code: string | null): string | null {
  return lookupErrorCode(code)?.message ?? null;
}

/**
 * 按稳定错误码映射下一步翻译键。
 *
 * @param code 原始错误码，可为 null
 * @returns 下一步翻译键；没有专用映射时返回 null，由调用方按状态码回退
 */
export function errorCodeNextStepKey(code: string | null): string | null {
  return lookupErrorCode(code)?.next ?? null;
}
