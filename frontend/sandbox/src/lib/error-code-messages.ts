/** 稳定错误码到文案键的映射 */

/** 平台错误码的首段 */
const PLATFORM_CODE_DOMAINS: readonly string[] = [
  'plugin',
  'authentication',
  'configuration',
  'host',
  'route',
  'endpoint',
  'request',
];

/** 单个错误码对应的主文案与下一步文案键 */
interface ErrorCodeKeys {
  message: string;
  next: string;
}

/** 错误码到文案键的映射表 */
const ERROR_CODE_KEYS: Readonly<Record<string, ErrorCodeKeys>> = {
  'plugin.developer_source_not_manageable': {
    message: 'errors.developerSource.message',
    next: 'errors.developerSource.next',
  },
  'plugin.dependency.blocked_by': {
    message: 'errors.dependencyBlocked.message',
    next: 'errors.dependencyBlocked.next',
  },
  'plugin.process_already_running': {
    message: 'errors.processAlreadyRunning.message',
    next: 'errors.processAlreadyRunning.next',
  },
  'plugin.already_installed': { message: 'errors.alreadyInstalled.message', next: 'errors.alreadyInstalled.next' },
  'plugin.downgrade_denied': { message: 'errors.downgradeDenied.message', next: 'errors.downgradeDenied.next' },
  'plugin.system_protected': { message: 'errors.systemProtected.message', next: 'errors.systemProtected.next' },
  'plugin.package.signature_invalid': {
    message: 'errors.signatureInvalid.message',
    next: 'errors.signatureInvalid.next',
  },
  'plugin.trust_unsigned': { message: 'errors.unsignedPackage.message', next: 'errors.unsignedPackage.next' },
  'plugin.process_environment_forbidden': {
    message: 'errors.forbiddenEnvironment.message',
    next: 'errors.forbiddenEnvironment.next',
  },
  'plugin.activation_quarantined': {
    message: 'errors.activationQuarantined.message',
    next: 'errors.activationQuarantined.next',
  },
  'plugin.controller.authorization_policy_missing': {
    message: 'errors.authorizationPolicyMissing.message',
    next: 'errors.authorizationPolicyMissing.next',
  },
  'plugin.cross_plugin_ambiguous': {
    message: 'errors.crossPluginAmbiguous.message',
    next: 'errors.crossPluginAmbiguous.next',
  },
  'plugin.reload_pending_restart': { message: 'errors.pendingRestart.message', next: 'errors.pendingRestart.next' },
  'plugin.enable_pending_restart': { message: 'errors.pendingRestart.message', next: 'errors.pendingRestart.next' },
  'plugin.watchdog_timeout': { message: 'errors.watchdogTimeout.message', next: 'errors.watchdogTimeout.next' },
  'plugin.activation_failed': { message: 'errors.activationFailed.message', next: 'errors.activationFailed.next' },
  'plugin.reload_failed': { message: 'errors.reloadFailed.message', next: 'errors.reloadFailed.next' },
  'plugin.reload_not_enabled': { message: 'errors.reloadNotEnabled.message', next: 'errors.reloadNotEnabled.next' },
  'plugin.not_found': { message: 'errors.pluginNotFound.message', next: 'errors.pluginNotFound.next' },
  'plugin.change_gate_busy': { message: 'errors.changeGateBusy.message', next: 'errors.changeGateBusy.next' },
  'plugin.administration_reentrant': {
    message: 'errors.changeGateBusy.message',
    next: 'errors.changeGateBusy.next',
  },
  'plugin.integrity_violated': {
    message: 'errors.integrityViolated.message',
    next: 'errors.integrityViolated.next',
  },
  'plugin.assembly_load_failed': {
    message: 'errors.assemblyLoadFailed.message',
    next: 'errors.assemblyLoadFailed.next',
  },
  'plugin.runtime_registration_closed': {
    message: 'errors.activationFailed.message',
    next: 'errors.activationFailed.next',
  },
  'plugin.host_pipeline_service_forbidden': {
    message: 'errors.activationFailed.message',
    next: 'errors.activationFailed.next',
  },
  'plugin.cross_plugin_lifetime_unsupported': {
    message: 'errors.activationFailed.message',
    next: 'errors.activationFailed.next',
  },
  'plugin.package.entry_missing_contract': {
    message: 'errors.packageInvalid.message',
    next: 'errors.packageInvalid.next',
  },
  'plugin.package.entry_constructor_invalid': {
    message: 'errors.packageInvalid.message',
    next: 'errors.packageInvalid.next',
  },
  'plugin.package.shared_contract_missing': {
    message: 'errors.packageInvalid.message',
    next: 'errors.packageInvalid.next',
  },
  'plugin.package.source_not_staging': {
    message: 'errors.packageInvalid.message',
    next: 'errors.packageInvalid.next',
  },
  'plugin.package.endpoint_file_missing': {
    message: 'errors.packageInvalid.message',
    next: 'errors.packageInvalid.next',
  },
  'plugin.furion_not_removable': {
    message: 'errors.furionNotRemovable.message',
    next: 'errors.furionNotRemovable.next',
  },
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
  'plugin.furion_version_incompatible': {
    message: 'errors.furionVersionIncompatible.message',
    next: 'errors.furionVersionIncompatible.next',
  },
  'plugin.feed.invalid_source': { message: 'errors.invalidRequest.message', next: 'errors.invalidRequest.next' },
  'plugin.feed.source_not_found': { message: 'errors.notFound.message', next: 'errors.notFound.next' },
  'plugin.feed.unreachable': { message: 'errors.feedUnreachable.message', next: 'errors.feedUnreachable.next' },
  'plugin.feed.protocol_invalid': {
    message: 'errors.feedProtocolInvalid.message',
    next: 'errors.feedProtocolInvalid.next',
  },
  'plugin.feed.package_not_found': {
    message: 'errors.feedPackageNotFound.message',
    next: 'errors.feedPackageNotFound.next',
  },
  'plugin.feed.package_invalid': {
    message: 'errors.feedPackageInvalid.message',
    next: 'errors.feedPackageInvalid.next',
  },
  'plugin.io.access_denied': {
    message: 'errors.packageAccessDenied.message',
    next: 'errors.packageAccessDenied.next',
  },
  'plugin.io.output_overwrites_source': {
    message: 'errors.packageOutputConflict.message',
    next: 'errors.packageOutputConflict.next',
  },
  'plugin.io.source_not_found': {
    message: 'errors.packageSourceNotFound.message',
    next: 'errors.packageSourceNotFound.next',
  },
  'plugin.signing_key_conflict': {
    message: 'errors.signingKeyConflict.message',
    next: 'errors.signingKeyConflict.next',
  },
  'plugin.signing_key_missing': {
    message: 'errors.signingKeyMissing.message',
    next: 'errors.signingKeyMissing.next',
  },
  'plugin.signing_key_invalid': {
    message: 'errors.signingKeyInvalid.message',
    next: 'errors.signingKeyInvalid.next',
  },
  'plugin.signing_key_not_found': {
    message: 'errors.signingKeyNotFound.message',
    next: 'errors.signingKeyNotFound.next',
  },
  'plugin.target_framework_incompatible': {
    message: 'errors.targetFrameworkIncompatible.message',
    next: 'errors.targetFrameworkIncompatible.next',
  },
  'plugin.contract_missing': {
    message: 'errors.contractIncompatible.message',
    next: 'errors.contractIncompatible.next',
  },
  'plugin.contract_incompatible': {
    message: 'errors.contractIncompatible.message',
    next: 'errors.contractIncompatible.next',
  },
  'plugin.dependency.missing': { message: 'errors.dependencyMissing.message', next: 'errors.dependencyMissing.next' },
  'plugin.dependency.disabled': {
    message: 'errors.dependencyDisabled.message',
    next: 'errors.dependencyDisabled.next',
  },
  'plugin.dependency.cycle': { message: 'errors.dependencyCycle.message', next: 'errors.dependencyCycle.next' },
  'plugin.dependency.self': { message: 'errors.dependencyCycle.message', next: 'errors.dependencyCycle.next' },
  'plugin.dependency.version_mismatch': {
    message: 'errors.dependencyVersion.message',
    next: 'errors.dependencyVersion.next',
  },
  'plugin.dependency.depth_exceeded': {
    message: 'errors.dependencyDepth.message',
    next: 'errors.dependencyDepth.next',
  },
  'plugin.process_start_failed': { message: 'errors.processFailed.message', next: 'errors.processFailed.next' },
  'plugin.process_unhealthy': { message: 'errors.processFailed.message', next: 'errors.processFailed.next' },
  'plugin.process_unexpected_exit': {
    message: 'errors.processFailed.message',
    next: 'errors.processFailed.next',
  },
  'plugin.process_proxy_failed': { message: 'errors.processFailed.message', next: 'errors.processFailed.next' },
  'plugin.process_proxy_timeout': { message: 'errors.processFailed.message', next: 'errors.processFailed.next' },
  'plugin.process_proxy_websocket_unsupported': {
    message: 'errors.processFailed.message',
    next: 'errors.processFailed.next',
  },
  'plugin.endpoint.invalid_request': {
    message: 'errors.invalidRequest.message',
    next: 'errors.invalidRequest.next',
  },
  'plugin.static_content_not_found': { message: 'errors.notFound.message', next: 'errors.notFound.next' },
  'plugin.store_unreadable': { message: 'errors.unavailable.message', next: 'errors.unavailable.next' },
  'plugin.identity_attribution_denied': { message: 'errors.forbidden.message', next: 'errors.forbidden.next' },
  'plugin.host_surface_registration_ignored': {
    message: 'errors.activationFailed.message',
    next: 'errors.activationFailed.next',
  },
  'plugin.unload_residue': { message: 'errors.unloadResidue.message', next: 'errors.unloadResidue.next' },
  'plugin.cleanup_abandoned': { message: 'errors.cleanupAbandoned.message', next: 'errors.cleanupAbandoned.next' },
  'plugin.watchdog_abandoned': { message: 'errors.watchdogAbandoned.message', next: 'errors.watchdogAbandoned.next' },
  'plugin.unhandled_exception': {
    message: 'errors.unhandledException.message',
    next: 'errors.unhandledException.next',
  },
  'configuration.invalid_key': { message: 'errors.configInvalidKey.message', next: 'errors.configInvalidKey.next' },
  'authentication.gate_missing': { message: 'errors.authGate.message', next: 'errors.authGate.next' },
  'authentication.gate_timeout': { message: 'errors.authGate.message', next: 'errors.authGate.next' },
  'authentication.gate_faulted': { message: 'errors.authGate.message', next: 'errors.authGate.next' },
  'authentication.exchange_invalid': {
    message: 'errors.authExchangeInvalid.message',
    next: 'errors.authExchangeInvalid.next',
  },
  'configuration.invalid_request': { message: 'errors.invalidRequest.message', next: 'errors.invalidRequest.next' },
  'configuration.protected_key': {
    message: 'errors.configProtectedKey.message',
    next: 'errors.configProtectedKey.next',
  },
  'configuration.unavailable': { message: 'errors.configUnavailable.message', next: 'errors.configUnavailable.next' },
  'user.claims_exceeded': { message: 'errors.claimsExceeded.message', next: 'errors.claimsExceeded.next' },
  'user.validation_failed': { message: 'errors.invalidRequest.message', next: 'errors.invalidRequest.next' },
  'user.username_conflict': { message: 'errors.usernameConflict.message', next: 'errors.usernameConflict.next' },
  'user.current_password_incorrect': { message: 'errors.currentPassword.message', next: 'errors.currentPassword.next' },
  'user.password_policy': { message: 'errors.passwordPolicy.message', next: 'errors.passwordPolicy.next' },
  'user.concurrent_update': { message: 'errors.concurrentUpdate.message', next: 'errors.concurrentUpdate.next' },
  'user.store_write_failed': { message: 'errors.storeWriteFailed.message', next: 'errors.storeWriteFailed.next' },
  'user.cannot_disable_self': { message: 'errors.cannotDisableSelf.message', next: 'errors.cannotDisableSelf.next' },
  'user.cannot_delete_self': { message: 'errors.cannotDeleteSelf.message', next: 'errors.cannotDeleteSelf.next' },
  'user.last_enabled_guard': { message: 'errors.lastEnabledGuard.message', next: 'errors.lastEnabledGuard.next' },
  'user.last_admin_guard': { message: 'errors.lastAdminGuard.message', next: 'errors.lastAdminGuard.next' },
  'user.roles_invalid': { message: 'errors.rolesInvalid.message', next: 'errors.rolesInvalid.next' },
  'role.name_conflict': { message: 'errors.roleNameConflict.message', next: 'errors.roleNameConflict.next' },
  'role.protected': { message: 'errors.roleProtected.message', next: 'errors.roleProtected.next' },
  'role.permissions_protected': {
    message: 'errors.rolePermissionsProtected.message',
    next: 'errors.rolePermissionsProtected.next',
  },
  'role.permission_invalid': {
    message: 'errors.rolePermissionInvalid.message',
    next: 'errors.rolePermissionInvalid.next',
  },
  'role.store_write_failed': {
    message: 'errors.roleStoreWriteFailed.message',
    next: 'errors.roleStoreWriteFailed.next',
  },
  'role.host_domain_required': {
    message: 'errors.roleHostDomainRequired.message',
    next: 'errors.roleHostDomainRequired.next',
  },
  'role.assignment_escalation': {
    message: 'errors.roleAssignmentEscalation.message',
    next: 'errors.roleAssignmentEscalation.next',
  },
  'tenant.forbidden': { message: 'errors.tenantForbidden.message', next: 'errors.tenantForbidden.next' },
  'host.restart_in_progress': { message: 'errors.restartInProgress.message', next: 'errors.restartInProgress.next' },
  'host.restart_handover_committed': {
    message: 'errors.restartHandoverCommitted.message',
    next: 'errors.restartHandoverCommitted.next',
  },
  'host.restart_failed': { message: 'errors.restartFailed.message', next: 'errors.restartFailed.next' },
  'host.garbage_collection_in_progress': {
    message: 'errors.gcInProgress.message',
    next: 'errors.gcInProgress.next',
  },
  'plugin.reserved_identity_overridden': {
    message: 'errors.reservedIdentityOverridden.message',
    next: 'errors.reservedIdentityOverridden.next',
  },
  'plugin.signature.untrusted': { message: 'errors.trustUntrusted.message', next: 'errors.trustUntrusted.next' },
  'authentication.external_login_unavailable': {
    message: 'errors.authExternalUnavailable.message',
    next: 'errors.authExternalUnavailable.next',
  },
  'authentication.invalid_credentials': {
    message: 'errors.authInvalidCredentials.message',
    next: 'errors.authInvalidCredentials.next',
  },
  'authentication.provider_not_found': {
    message: 'errors.authProviderNotFound.message',
    next: 'errors.authProviderNotFound.next',
  },
  'setup.completed': { message: 'errors.setupCompleted.message', next: 'errors.setupCompleted.next' },
  'setup.token_invalid': { message: 'errors.setupTokenInvalid.message', next: 'errors.setupTokenInvalid.next' },
  'setup.concurrent': { message: 'errors.setupConcurrent.message', next: 'errors.setupConcurrent.next' },

  'authentication.forbidden': { message: 'errors.forbidden.message', next: 'errors.forbidden.next' },
  'authentication.invalid_request': { message: 'errors.invalidRequest.message', next: 'errors.invalidRequest.next' },
  'authentication.invalid_token': { message: 'errors.sessionExpired.message', next: 'errors.sessionExpired.next' },
  'authentication.issuer_missing': { message: 'errors.authGate.message', next: 'errors.authGate.next' },
  'authentication.not_authenticated': { message: 'errors.sessionExpired.message', next: 'errors.sessionExpired.next' },
  'authentication.provider_faulted': { message: 'errors.authGate.message', next: 'errors.authGate.next' },
  'authentication.revoker_missing': { message: 'errors.authGate.message', next: 'errors.authGate.next' },
  'authentication.state_invalid': {
    message: 'errors.authExchangeInvalid.message',
    next: 'errors.authExchangeInvalid.next',
  },
  'brain.startup_refused_unsafe_defaults': {
    message: 'errors.unavailable.message',
    next: 'errors.unavailable.next',
  },
  'discovery.declaration_failed': { message: 'errors.activationFailed.message', next: 'errors.activationFailed.next' },
  'endpoint.body_too_large': { message: 'errors.tooLarge.message', next: 'errors.tooLarge.next' },
  'endpoint.operation_failed': { message: 'errors.server.message', next: 'errors.server.next' },
  'event.attribution_denied': { message: 'errors.forbidden.message', next: 'errors.forbidden.next' },
  'event.host_only_publisher': { message: 'errors.forbidden.message', next: 'errors.forbidden.next' },
  'event.operation_failed': { message: 'errors.server.message', next: 'errors.server.next' },
  'event.partition_full': { message: 'errors.server.message', next: 'errors.server.next' },
  'event.partition_reentrant': { message: 'errors.server.message', next: 'errors.server.next' },
  'event.publish_depth_exceeded': { message: 'errors.server.message', next: 'errors.server.next' },
  'event.tenant_attribution_denied': { message: 'errors.forbidden.message', next: 'errors.forbidden.next' },
  'module.conflict': { message: 'errors.conflict.message', next: 'errors.conflict.next' },
  'module.cycle': { message: 'errors.packageInvalid.message', next: 'errors.packageInvalid.next' },
  'module.duplicate': { message: 'errors.packageInvalid.message', next: 'errors.packageInvalid.next' },
  'module.failed': { message: 'errors.activationFailed.message', next: 'errors.activationFailed.next' },
  'module.missing': { message: 'errors.packageInvalid.message', next: 'errors.packageInvalid.next' },
  'module.self_dependency': { message: 'errors.packageInvalid.message', next: 'errors.packageInvalid.next' },
  'plugin_call.remote_failed': { message: 'errors.server.message', next: 'errors.server.next' },
  'plugin_call.response_too_large': { message: 'errors.tooLarge.message', next: 'errors.tooLarge.next' },
  'plugin_call.self_call': { message: 'errors.invalidRequest.message', next: 'errors.invalidRequest.next' },
  'request.plugin_call_denied': { message: 'errors.forbidden.message', next: 'errors.forbidden.next' },
  'request.plugin_call_depth_exceeded': {
    message: 'errors.invalidRequest.message',
    next: 'errors.invalidRequest.next',
  },
  'request.plugin_call_invalid': { message: 'errors.invalidRequest.message', next: 'errors.invalidRequest.next' },
  'request.plugin_call_missing': { message: 'errors.notFound.message', next: 'errors.notFound.next' },
  'request.plugin_call_replay': { message: 'errors.conflict.message', next: 'errors.conflict.next' },
  'request.plugin_call_too_large': { message: 'errors.tooLarge.message', next: 'errors.tooLarge.next' },
  'request.signature_invalid': { message: 'errors.signatureInvalid.message', next: 'errors.signatureInvalid.next' },
  'request.signature_missing': { message: 'errors.invalidRequest.message', next: 'errors.invalidRequest.next' },
  'request.signature_replay': { message: 'errors.conflict.message', next: 'errors.conflict.next' },
  'request.signature_too_large': { message: 'errors.tooLarge.message', next: 'errors.tooLarge.next' },
  'request.signature_unauthenticated': { message: 'errors.unauthorized.message', next: 'errors.unauthorized.next' },
  'route.controller_conflict': { message: 'errors.conflict.message', next: 'errors.conflict.next' },
  'route.mapping_conflict': { message: 'errors.conflict.message', next: 'errors.conflict.next' },
  'route.prefix_conflict': { message: 'errors.conflict.message', next: 'errors.conflict.next' },
  'serialization.operation_failed': { message: 'errors.schema.message', next: 'errors.schema.next' },
  'tenant.invalid': { message: 'errors.tenantForbidden.message', next: 'errors.tenantForbidden.next' },
  'tenant.unavailable': { message: 'errors.unavailable.message', next: 'errors.unavailable.next' },
};

/** 返回错误码的查表候选 */
function codeCandidates(code: string): string[] {
  const separator = code.indexOf('.');
  if (separator <= 0) return [code];
  const domain = code.slice(0, separator);
  if (PLATFORM_CODE_DOMAINS.includes(domain)) return [code];
  const shortCode = code.slice(separator + 1);
  return shortCode.length > 0 && shortCode !== code ? [shortCode, code] : [code];
}

/** 归一化错误码 */
export function bareErrorCode(code: string | null): string | null {
  if (code === null) return null;
  return codeCandidates(code)[0] ?? null;
}

/** 按候选顺序在映射表里取第一个命中的键组 */
function lookupErrorCode(code: string | null): ErrorCodeKeys | null {
  if (code === null) return null;
  for (const candidate of codeCandidates(code)) {
    const keys = ERROR_CODE_KEYS[candidate];
    if (keys !== undefined) return keys;
  }
  return null;
}

/** 按稳定错误码映射主文案翻译键 */
export function errorCodeMessageKey(code: string | null): string | null {
  return lookupErrorCode(code)?.message ?? null;
}

/** 按稳定错误码映射下一步翻译键 */
export function errorCodeNextStepKey(code: string | null): string | null {
  return lookupErrorCode(code)?.next ?? null;
}
