/**
 * 稳定错误码到文案键的映射
 *
 * 表键使用短码：平台码形如 `plugin.*`/`configuration.*`，插件域短码形如 `user.*`
 */

/** 平台错误码的首段；这些码按原样查表 */
const PLATFORM_CODE_DOMAINS: readonly string[] = [
  'plugin',
  'authentication',
  'configuration',
  'route',
  'endpoint',
  'request'
];

/** 单个错误码对应的主文案与下一步文案键 */
interface ErrorCodeKeys {
  message: string;
  next: string;
}

/**
 * 错误码到文案键的映射表
 *
 * 未知码不进表，调用方按状态码回退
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
  'plugin.reload_not_enabled': { message: 'errors.reloadNotEnabled.message', next: 'errors.reloadNotEnabled.next' },
  'plugin.not_found': { message: 'errors.pluginNotFound.message', next: 'errors.pluginNotFound.next' },
  'plugin.change_gate_busy': { message: 'errors.changeGateBusy.message', next: 'errors.changeGateBusy.next' },
  'plugin.furion_not_removable': { message: 'errors.furionNotRemovable.message', next: 'errors.furionNotRemovable.next' },
  'plugin.trust_untrusted': { message: 'errors.trustUntrusted.message', next: 'errors.trustUntrusted.next' },
  'plugin.trust_self_lock': { message: 'errors.trustSelfLock.message', next: 'errors.trustSelfLock.next' },
  'plugin.id_reserved': { message: 'errors.idReserved.message', next: 'errors.idReserved.next' },
  'plugin.license_missing': { message: 'errors.licenseMissing.message', next: 'errors.licenseMissing.next' },
  'plugin.license_invalid': { message: 'errors.licenseInvalid.message', next: 'errors.licenseInvalid.next' },
  'plugin.root_mount_occupied': { message: 'errors.mountOccupied.message', next: 'errors.mountOccupied.next' },
  'plugin.admin_mount_occupied': { message: 'errors.mountOccupied.message', next: 'errors.mountOccupied.next' },
  'plugin.package.invalid': { message: 'errors.packageInvalid.message', next: 'errors.packageInvalid.next' },
  'plugin.package.invalid_manifest': { message: 'errors.packageInvalid.message', next: 'errors.packageInvalid.next' },
  'plugin.package.manifest_not_found': { message: 'errors.packageInvalid.message', next: 'errors.packageInvalid.next' },
  'plugin.furion_version_incompatible': { message: 'errors.furionVersionIncompatible.message', next: 'errors.furionVersionIncompatible.next' },
  'plugin.target_framework_incompatible': { message: 'errors.targetFrameworkIncompatible.message', next: 'errors.targetFrameworkIncompatible.next' },
  'plugin.contract_missing': { message: 'errors.contractIncompatible.message', next: 'errors.contractIncompatible.next' },
  'plugin.contract_incompatible': { message: 'errors.contractIncompatible.message', next: 'errors.contractIncompatible.next' },
  'plugin.dependency.missing': { message: 'errors.dependencyMissing.message', next: 'errors.dependencyMissing.next' },
  'plugin.dependency.disabled': { message: 'errors.dependencyDisabled.message', next: 'errors.dependencyDisabled.next' },
  'plugin.dependency.cycle': { message: 'errors.dependencyCycle.message', next: 'errors.dependencyCycle.next' },
  'plugin.dependency.self': { message: 'errors.dependencyCycle.message', next: 'errors.dependencyCycle.next' },
  'plugin.dependency.version_mismatch': { message: 'errors.dependencyVersion.message', next: 'errors.dependencyVersion.next' },
  'plugin.dependency.depth_exceeded': { message: 'errors.dependencyDepth.message', next: 'errors.dependencyDepth.next' },
  'plugin.process_start_failed': { message: 'errors.processFailed.message', next: 'errors.processFailed.next' },
  'plugin.process_unhealthy': { message: 'errors.processFailed.message', next: 'errors.processFailed.next' },
  'plugin.process_proxy_failed': { message: 'errors.processFailed.message', next: 'errors.processFailed.next' },
  'plugin.process_proxy_timeout': { message: 'errors.processFailed.message', next: 'errors.processFailed.next' },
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
 * 返回错误码的查表候选，按优先级排列
 *
 * 平台码只保留原样；插件域码先取首段之后的短码，再退回完整码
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
 * 归一化错误码：平台码原样返回，插件域码返回首段之后的短码
 *
 * @param code 原始错误码，可为 null
 * @returns 归一化后的错误码；入参为 null 时返回 null
 */
export function bareErrorCode(code: string | null): string | null {
  if (code === null) return null;
  return codeCandidates(code)[0] ?? null;
}

/**
 * 按候选顺序在映射表里取第一个命中的键组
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
 * 按稳定错误码映射主文案翻译键
 *
 * @param code 原始错误码，可为 null
 * @returns 主文案翻译键；没有专用映射时返回 null，由调用方按状态码回退
 */
export function errorCodeMessageKey(code: string | null): string | null {
  return lookupErrorCode(code)?.message ?? null;
}

/**
 * 按稳定错误码映射下一步翻译键
 *
 * @param code 原始错误码，可为 null
 * @returns 下一步翻译键；没有专用映射时返回 null，由调用方按状态码回退
 */
export function errorCodeNextStepKey(code: string | null): string | null {
  return lookupErrorCode(code)?.next ?? null;
}
