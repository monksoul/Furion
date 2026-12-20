import { describe, expect, it } from 'vitest';
import type { ZodType } from 'zod';
import {
  AuditEntryListSchema,
  BootstrapSchema,
  CleanupDeadLetterSchema,
  CurrentUserSchema,
  DiscoverySchema,
  EventListSchema,
  HostHealthSchema,
  LogListSchema,
  MetricsSchema,
  OperationResultSchema,
  PendingRestartSchema,
  PluginDetailSchema,
  PluginListSchema,
  PluginSlotSchema,
  PluginStateSchema,
  PluginTrustStatusSchema,
  ResidueProbeSchema,
  ResidueSchema,
  RestartResultSchema,
  SettingsSchema,
  SettingsWriteRequestSchema,
  SettingsWriteSchema,
  TokenPairSchema,
  TrustedAuthorApproveRequestSchema,
  TrustedAuthorSchema,
  WatchdogSchema,
} from '@/lib/api/schemas';
import {
  discoveryDeclarationKey,
  discoveryStatusKey,
  pluginSlotKey,
  pluginStateKey,
  pluginTrustKey,
  residueStatusKey,
  restartReasonKey,
} from '@/lib/enums';

function accepted<T>(schema: ZodType<T>, value: unknown): T {
  const result = schema.safeParse(value);
  if (!result.success) {
    throw new Error('载荷未通过 schema：' + result.error.issues.map((issue) => issue.path.join('.')).join(', '));
  }
  return result.data;
}

interface BootstrapFrontendFixture {
  path: string;
  entry: string;
  icon: string | null;
  basePath: string | null;
  cachePolicy: string | null;
}

interface BootstrapPluginFixture {
  pluginId: string;
  version: string;
  name: string;
  description: string | null;
  assetsBase: string;
  frontend: BootstrapFrontendFixture;
}

interface BootstrapFixture {
  apiPrefix: string;
  brainVersion: string;
  plugins: BootstrapPluginFixture[];
}

function bootstrapPayload(): BootstrapFixture {
  return {
    apiPrefix: '/furion',
    brainVersion: '6.0.0+build.9',
    plugins: [
      {
        pluginId: 'demo',
        version: '1.2.3',
        name: 'Demo',
        description: null,
        assetsBase: '/furion/demo/app',
        frontend: {
          path: 'wwwroot',
          entry: 'index.html',
          icon: '/furion/demo/app/icon.png',
          basePath: 'app',
          cachePolicy: 'no-store',
        },
      },
    ],
  };
}

function pluginDetailPayload(): Record<string, unknown> {
  return {
    identity: {
      pluginId: 'demo',
      name: 'Demo',
      version: '1.0.0',
      state: 'enabled',
      source: 'installed',
      failure: null,
    },
    about: {
      description: '示例插件',
      author: 'Furion',
      company: null,
      contactEmail: null,
      contactUrl: null,
      license: 'MIT',
      repository: null,
      targetFurionVersion: '6.0',
      iconUrl: null,
      homepage: null,
    },
    deployment: {
      shape: 'process',
      slot: 'plugin',
      entry: null,
      system: false,
      hasFrontend: true,
      hasProcess: true,
      targetFrameworks: ['net11.0'],
      sharedContracts: ['Demo.Contracts'],
      hostAssemblies: [],
    },
    dependencies: [{ id: 'core', constraint: '>= 1.0.0' }],
    nugetPackages: { 'Newtonsoft.Json': '13.0.3' },
    endpoints: [{ method: 'GET', path: '/hello', permission: 'demo.hello', anonymous: false }],
    signature: { signed: true, signer: 'Furion', fingerprint: 'A'.repeat(64), signedAt: '2026-11-28T00:00:00+08:00' },
    licensing: { required: true },
    documents: { readme: '# Demo', license: null, changelog: null },
  };
}

describe('console schemas', () => {
  it('accepts every plugin mount slot exposed by the host', () => {
    for (const slot of ['unknown', 'plugin', 'admin', 'root', 'fixed']) {
      expect(PluginSlotSchema.safeParse(slot).success).toBe(true);
    }
  });

  it('accepts every plugin state exposed by the host', () => {
    for (const state of ['unknown', 'installed', 'enabled', 'disabled', 'failed']) {
      expect(PluginStateSchema.safeParse(state).success).toBe(true);
    }
  });

  it('parses a plugin row with unknown state and slot instead of failing the whole list', () => {
    const parsed = PluginDetailSchema.safeParse({
      identity: {
        pluginId: 'legacy',
        name: 'Legacy',
        version: '0.1.0',
        state: 'unknown',
        source: 'installed',
        failure: null,
      },
      about: {
        description: null,
        author: null,
        company: null,
        contactEmail: null,
        contactUrl: null,
        license: null,
        repository: null,
        targetFurionVersion: null,
        iconUrl: null,
        homepage: null,
      },
      deployment: {
        shape: 'inProcess',
        slot: 'unknown',
        entry: null,
        system: false,
        hasFrontend: false,
        hasProcess: false,
        targetFrameworks: [],
        sharedContracts: [],
        hostAssemblies: [],
      },
      dependencies: [],
      nugetPackages: {},
      endpoints: [],
      signature: { signed: false, signer: null, fingerprint: null, signedAt: null },
      licensing: null,
    });

    expect(parsed.success).toBe(true);
    expect(parsed.success ? parsed.data.identity.state : null).toBe('unknown');
    expect(parsed.success ? parsed.data.deployment.slot : null).toBe('unknown');
  });

  it('parses plugin documents when the host provides them', () => {
    const parsed = PluginDetailSchema.safeParse({
      identity: {
        pluginId: 'demo',
        name: 'Demo',
        version: '1.0.0',
        state: 'enabled',
        source: 'installed',
        failure: null,
      },
      about: {
        description: null,
        author: null,
        company: null,
        contactEmail: null,
        contactUrl: null,
        license: null,
        repository: null,
        targetFurionVersion: null,
        iconUrl: null,
        homepage: null,
      },
      deployment: {
        shape: 'inProcess',
        slot: 'plugin',
        entry: 'Demo.dll',
        system: false,
        hasFrontend: false,
        hasProcess: false,
        targetFrameworks: ['net11.0'],
        sharedContracts: [],
        hostAssemblies: ['Acme.Common'],
      },
      dependencies: [],
      nugetPackages: {},
      endpoints: [],
      signature: { signed: false, signer: null, fingerprint: null, signedAt: null },
      licensing: { required: true },
      documents: { readme: '# Demo', license: null, changelog: null },
    });

    expect(parsed.success).toBe(true);
    expect(parsed.success ? parsed.data.documents?.readme : null).toBe('# Demo');
    expect(parsed.success ? parsed.data.licensing?.required : null).toBe(true);
  });

  it('accepts a token pair without the optional refresh expiry and with it', () => {
    const base = { accessToken: 'a', refreshToken: 'r', accessTokenExpiresAtUtc: '2026-01-01T00:00:00Z' };
    expect(TokenPairSchema.safeParse(base).success).toBe(true);
    expect(TokenPairSchema.safeParse({ ...base, refreshTokenExpiresAtUtc: null }).success).toBe(true);
    expect(TokenPairSchema.safeParse({ ...base, refreshTokenExpiresAtUtc: '2026-02-01T00:00:00Z' }).success).toBe(true);
  });

  it('requires the captureEnabled snapshot on event lists', () => {
    const list = { items: [], total: 0, page: 1, pageSize: 20, plugins: [] };
    expect(EventListSchema.safeParse({ ...list, captureEnabled: false }).success).toBe(true);
    expect(EventListSchema.safeParse({ ...list, captureEnabled: true }).success).toBe(true);
    expect(EventListSchema.safeParse(list).success).toBe(false);
    expect(EventListSchema.safeParse({ ...list, captureEnabled: null }).success).toBe(false);
    expect(EventListSchema.safeParse({ ...list, captureEnabled: 'false' }).success).toBe(false);
  });

  it('accepts cleanup dead letters and rejects rows without a usable identity', () => {
    expect(CleanupDeadLetterSchema.safeParse({ pluginId: 'ghost', attempts: 3 }).success).toBe(true);
    expect(CleanupDeadLetterSchema.safeParse({ pluginId: 'ghost' }).success).toBe(false);
    expect(CleanupDeadLetterSchema.safeParse({ pluginId: 'ghost', attempts: '3' }).success).toBe(false);
    expect(CleanupDeadLetterSchema.safeParse({ attempts: 3 }).success).toBe(false);
  });
});

describe('引导载荷契约', () => {
  it('收下 frontend 的 icon 与 cachePolicy，并为 null 值保留字段', () => {
    const parsed = accepted(BootstrapSchema, bootstrapPayload());
    expect(parsed.apiPrefix).toBe('/furion');
    expect(parsed.brainVersion).toBe('6.0.0+build.9');
    expect(parsed.plugins[0]?.frontend.icon).toBe('/furion/demo/app/icon.png');
    expect(parsed.plugins[0]?.frontend.cachePolicy).toBe('no-store');
    expect(parsed.plugins[0]?.frontend.basePath).toBe('app');

    const nullables = bootstrapPayload();
    const frontend = nullables.plugins[0]!.frontend;
    frontend.icon = null;
    frontend.basePath = null;
    frontend.cachePolicy = null;
    const parsedNullables = accepted(BootstrapSchema, nullables);
    expect(parsedNullables.plugins[0]?.frontend.icon).toBeNull();
    expect(parsedNullables.plugins[0]?.frontend.cachePolicy).toBeNull();
  });

  it('frontend 缺少 icon 或 cachePolicy 时判为契约不匹配', () => {
    const payload = bootstrapPayload();
    delete (payload.plugins[0]!.frontend as { icon?: unknown }).icon;
    expect(BootstrapSchema.safeParse(payload).success).toBe(false);

    const missingCache = bootstrapPayload();
    delete (missingCache.plugins[0]!.frontend as { cachePolicy?: unknown }).cachePolicy;
    expect(BootstrapSchema.safeParse(missingCache).success).toBe(false);
  });

  it('保留载荷里 schema 未声明的字段', () => {
    const payload = { ...bootstrapPayload(), futureField: 'kept' };
    const parsed = accepted(BootstrapSchema, payload) as unknown as Record<string, unknown>;
    expect(parsed.futureField).toBe('kept');
  });
});

describe('插件列表契约', () => {
  it('列表行必须带 publicPath，且允许为 null', () => {
    const row = {
      pluginId: 'demo',
      name: 'Demo',
      version: '1.0.0',
      state: 'enabled',
      source: 'installed',
      slot: 'plugin',
      shape: 'inProcess',
      system: false,
      iconUrl: null,
      publicPath: '/furion/demo',
    };
    const parsed = accepted(PluginListSchema, { items: [row] });
    expect(parsed.items[0]?.publicPath).toBe('/furion/demo');
    expect(PluginListSchema.safeParse({ items: [{ ...row, publicPath: null }] }).success).toBe(true);

    const withoutPublicPath: Record<string, unknown> = { ...row };
    delete withoutPublicPath.publicPath;
    expect(PluginListSchema.safeParse({ items: [withoutPublicPath] }).success).toBe(false);
  });

  it('列表行 dependents 可缺省，存在时保留依赖者标识', () => {
    const row = {
      pluginId: 'demo',
      name: 'Demo',
      version: '1.0.0',
      state: 'enabled',
      source: 'installed',
      slot: 'plugin',
      shape: 'inProcess',
      system: false,
      iconUrl: null,
      publicPath: '/furion/demo',
    };
    const parsed = accepted(PluginListSchema, { items: [{ ...row, dependents: ['consumer'] }] });
    expect(parsed.items[0]?.dependents).toEqual(['consumer']);
    const legacy = accepted(PluginListSchema, { items: [row] });
    expect(legacy.items[0]?.dependents).toBeUndefined();
  });
});

describe('插件详情契约', () => {
  it('按后端字段名解析详情：nugetPackages 小写 n、signedAt、licensing/documents 可为 null', () => {
    const parsed = accepted(PluginDetailSchema, pluginDetailPayload());
    expect(parsed.nugetPackages).toEqual({ 'Newtonsoft.Json': '13.0.3' });
    expect(parsed.signature.signed).toBe(true);
    expect(parsed.signature.signedAt).toBe('2026-11-28T00:00:00+08:00');
    expect(parsed.licensing?.required).toBe(true);
    expect(parsed.documents?.readme).toBe('# Demo');

    const nullable = { ...pluginDetailPayload(), licensing: null, documents: null };
    const parsedNullable = accepted(PluginDetailSchema, nullable);
    expect(parsedNullable.licensing).toBeNull();
    expect(parsedNullable.documents).toBeNull();
  });

  it('把 nuGetPackages 这种错误大小写判为契约不匹配', () => {
    const payload = pluginDetailPayload() as Record<string, unknown>;
    delete payload.nugetPackages;
    payload.nuGetPackages = {};
    expect(PluginDetailSchema.safeParse(payload).success).toBe(false);
  });

  it('旧宿主缺少 documents 时按 null 处理，未声明的字段不丢弃', () => {
    const payload = pluginDetailPayload() as Record<string, unknown>;
    delete payload.documents;
    payload.futureSection = { level: 3 };
    const parsed = accepted(PluginDetailSchema, payload) as unknown as Record<string, unknown>;
    expect(parsed.documents).toBeNull();
    expect(parsed.futureSection).toEqual({ level: 3 });
  });

  it('P1 详情字段可缺省：信任状态、安装时间、管理面契约、端点说明与依赖者', () => {
    const payload = pluginDetailPayload() as Record<string, unknown>;
    payload.identity = {
      ...(payload.identity as Record<string, unknown>),
      trustStatus: 'trusted',
      installedAtUtc: '2026-11-28T00:00:00+08:00',
    };
    payload.deployment = {
      ...(payload.deployment as Record<string, unknown>),
      administrationContracts: ['Furion.Sandbox.Contracts.IPluginManagement'],
    };
    payload.endpoints = [
      {
        method: 'GET',
        path: '/hello',
        permission: null,
        anonymous: false,
        description: 'Greets the caller.',
      },
    ];
    payload.dependents = ['consumer'];
    const parsed = accepted(PluginDetailSchema, payload);
    expect(parsed.identity.trustStatus).toBe('trusted');
    expect(parsed.identity.installedAtUtc).toBe('2026-11-28T00:00:00+08:00');
    expect(parsed.deployment.administrationContracts).toEqual(['Furion.Sandbox.Contracts.IPluginManagement']);
    expect(parsed.endpoints[0]?.description).toBe('Greets the caller.');
    expect(parsed.dependents).toEqual(['consumer']);

    const legacy = accepted(PluginDetailSchema, pluginDetailPayload());
    expect(legacy.identity.trustStatus).toBeUndefined();
    expect(legacy.identity.installedAtUtc).toBeUndefined();
    expect(legacy.deployment.administrationContracts).toBeUndefined();
    expect(legacy.endpoints[0]?.description).toBeUndefined();
    expect(legacy.dependents).toBeUndefined();
  });

  it('信任状态只接受 unsigned/trusted/untrusted/unknown 并映射文案键', () => {
    for (const status of ['unsigned', 'trusted', 'untrusted', 'unknown']) {
      expect(PluginTrustStatusSchema.safeParse(status).success).toBe(true);
      expect(pluginTrustKey(status)).toBe('trustStatus' + status.charAt(0).toUpperCase() + status.slice(1));
    }
    expect(PluginTrustStatusSchema.safeParse('signed').success).toBe(false);
  });
});

describe('诊断台账契约', () => {
  it('残留行收下 status/probes/staleBackup/leaks/suspectedCauses/deepDiagnosisHint', () => {
    const payload = {
      pluginId: 'demo',
      status: 'leak-suspected',
      checkedAtUtc: '2026-11-28T00:00:00+08:00',
      staleBackup: true,
      leaks: [{ source: 'static-caches', retainedCount: 3, recommendation: 'Clear it.', detail: 'Demo.Cache (3)' }],
      probes: [{ source: 'static-caches', status: 'unknown' }],
      suspectedCauses: ['Load context pinned.'],
      deepDiagnosisHint: 'Run dotnet-dump.',
    };
    const parsed = accepted(ResidueSchema, payload);
    expect(parsed.checkedAtUtc).toBe('2026-11-28T00:00:00+08:00');
    expect(parsed.staleBackup).toBe(true);
    expect(parsed.leaks[0]?.retainedCount).toBe(3);
    expect(parsed.probes[0]?.status).toBe('unknown');
    expect(parsed.suspectedCauses).toEqual(['Load context pinned.']);
    expect(parsed.deepDiagnosisHint).toBe('Run dotnet-dump.');

    const legacy: Record<string, unknown> = { ...payload };
    delete legacy.checkedAtUtc;
    expect(accepted(ResidueSchema, legacy).checkedAtUtc).toBeUndefined();
  });

  it('残留状态覆盖 clean/no-load-context/restart-pending/leak-suspected，并兜底未知值', () => {
    for (const status of ['clean', 'no-load-context', 'restart-pending', 'leak-suspected']) {
      expect(ResidueSchema.safeParse({ pluginId: 'demo', status }).success).toBe(true);
    }
    expect(ResidueSchema.safeParse({ pluginId: 'demo', status: 'unknown' }).success).toBe(true);
  });

  it('探针状态覆盖 clean/leak/failed/unknown 并拒绝未知值', () => {
    for (const status of ['clean', 'leak', 'failed', 'unknown']) {
      expect(ResidueProbeSchema.safeParse({ source: 'x', status }).success).toBe(true);
    }
    expect(ResidueProbeSchema.safeParse({ source: 'x', status: 'maybe' }).success).toBe(false);
  });

  it('待重启 reason 保留字符串兜底，未知原因不会让整表解析失败', () => {
    const base = { pluginId: 'demo', version: '1.0.0' };
    for (const reason of ['unload', 'disable', 'upgrade', 'contract', 'reboot']) {
      expect(PendingRestartSchema.safeParse({ ...base, reason }).success).toBe(true);
    }
  });
});

describe('受信作者与操作结果契约', () => {
  it('受信作者 source 只有 config 与 admin', () => {
    for (const source of ['config', 'admin']) {
      expect(
        TrustedAuthorSchema.safeParse({ fingerprint: 'A'.repeat(64), label: null, source, approvedBy: null }).success,
      ).toBe(true);
    }
    expect(
      TrustedAuthorSchema.safeParse({ fingerprint: 'A'.repeat(64), label: null, source: 'runtime', approvedBy: null })
        .success,
    ).toBe(false);
  });

  it('批准受信作者请求体只收 64 位十六进制指纹，label 可省略', () => {
    expect(TrustedAuthorApproveRequestSchema.safeParse({ fingerprint: 'a'.repeat(64) }).success).toBe(true);
    expect(
      TrustedAuthorApproveRequestSchema.safeParse({ fingerprint: 'A'.repeat(64), label: '内部构建' }).success,
    ).toBe(true);
    expect(TrustedAuthorApproveRequestSchema.safeParse({ fingerprint: 'A'.repeat(64), label: null }).success).toBe(
      true,
    );
    expect(TrustedAuthorApproveRequestSchema.safeParse({ fingerprint: 'xyz' }).success).toBe(false);
    expect(TrustedAuthorApproveRequestSchema.safeParse({ fingerprint: 'G'.repeat(64) }).success).toBe(false);
  });

  it('操作结果 state 只有 completed 与 uninstalling', () => {
    for (const state of ['completed', 'uninstalling']) {
      expect(OperationResultSchema.safeParse({ plugins: ['demo'], state }).success).toBe(true);
    }
    expect(OperationResultSchema.safeParse({ plugins: ['demo'], state: 'uninstalled' }).success).toBe(false);
  });

  it('宿主重启响应允许 failureReason 为 null 并可选带交接状态', () => {
    const ok = accepted(RestartResultSchema, { restarted: true, failureReason: null, handoverCommitted: true });
    expect(ok.restarted).toBe(true);
    expect(ok.handoverCommitted).toBe(true);
    const failed = accepted(RestartResultSchema, {
      restarted: false,
      failureReason: 'port in use',
      handoverCommitted: false,
    });
    expect(failed.failureReason).toBe('port in use');
    expect(failed.handoverCommitted).toBe(false);
    const legacy = accepted(RestartResultSchema, { restarted: true, failureReason: null });
    expect(legacy.handoverCommitted).toBeUndefined();
    expect(legacy.code).toBeUndefined();
    const coded = accepted(RestartResultSchema, {
      restarted: false,
      failureReason: 'already running',
      handoverCommitted: false,
      code: 'host.restart_in_progress',
    });
    expect(coded.code).toBe('host.restart_in_progress');
  });
});

describe('观测与设置契约', () => {
  it('事件行带 targetPluginId 与可为 null 的 data', () => {
    const list = accepted(EventListSchema, {
      items: [
        {
          timestampUtc: '2026-11-28T00:00:00+08:00',
          pluginId: null,
          targetPluginId: 'demo',
          eventType: 'Demo.Loaded',
          level: 'information',
          message: 'ok',
          data: null,
        },
      ],
      total: 1,
      page: 1,
      pageSize: 20,
      plugins: ['demo', 'furion'],
      captureEnabled: true,
    });
    expect(list.items[0]?.targetPluginId).toBe('demo');
    expect(list.items[0]?.data).toBeNull();
  });

  it('日志行带首行摘要 exception', () => {
    const list = accepted(LogListSchema, {
      items: [
        {
          timestampUtc: '2026-11-28T00:00:00+08:00',
          level: 'error',
          category: 'Demo',
          message: 'boom',
          exception: 'System.Exception: boom',
        },
      ],
      total: 1,
      page: 1,
      pageSize: 20,
    });
    expect(list.items[0]?.exception).toBe('System.Exception: boom');
  });

  it('发现响应区分 summary 与最多 20 条的 items', () => {
    const discovery = accepted(DiscoverySchema, {
      summary: { total: 1, active: 1, superseded: 0, failed: 0, generatedAtUtc: '2026-11-28T00:00:00+08:00' },
      plugins: ['demo', 'furion'],
      items: [
        {
          pluginId: 'demo',
          family: 'demo',
          contractTypeName: null,
          implementationTypeName: 'Demo.Impl',
          sourceAssembly: 'Demo',
          declarationKind: 'attribute',
          status: 'active',
          failureCode: null,
          timestampUtc: '2026-11-28T00:00:00+08:00',
        },
      ],
    });
    expect(discovery.summary.total).toBe(1);
    expect(discovery.items[0]?.failureCode).toBeNull();
    expect(discovery.plugins).toEqual(['demo', 'furion']);
  });

  it('指标响应的三层计数都是数字', () => {
    const metrics = accepted(MetricsSchema, {
      eventDelivery: { published: 3, delivered: 3, failed: 0, canceled: 0, handlers: 1, partitions: 1 },
      buffers: { events: 2, logs: 4 },
      watchdog: { timeouts: 5, activeGuards: 1 },
    });
    expect(metrics.eventDelivery.published).toBe(3);
    expect(metrics.watchdog.timeouts).toBe(5);
  });

  it('设置响应 storage 只有 file 与 memory，写入结果带 note', () => {
    for (const storage of ['file', 'memory']) {
      expect(SettingsSchema.safeParse({ entries: [], storage }).success).toBe(true);
    }
    expect(SettingsSchema.safeParse({ entries: [], storage: 'database' }).success).toBe(false);
    const parsed = accepted(SettingsSchema, {
      entries: [
        {
          key: 'Furion:PluginHost:InstallDirectory',
          value: 'furion-plugins',
          provider: 'JsonConfigurationProvider',
          isSecret: false,
          isOverridden: true,
          origin: '/srv/furion/appsettings.json',
        },
        { key: 'Logging:LogLevel:Default', value: 'Information', provider: 'EnvironmentVariables', isSecret: false },
      ],
      storage: 'file',
    });
    expect(parsed.entries[0]?.isOverridden).toBe(true);
    expect(parsed.entries[0]?.origin).toBe('/srv/furion/appsettings.json');
    expect(parsed.entries[1]?.isOverridden).toBeUndefined();
    expect(parsed.entries[1]?.origin).toBeUndefined();
    const write = accepted(SettingsWriteSchema, {
      key: 'Furion:RoutePrefix',
      changed: false,
      note: 'The change is not persisted.',
    });
    expect(write.changed).toBe(false);
    expect(write.note).toBe('The change is not persisted.');
  });

  it('当前用户响应的 mustChangePassword 可缺省，旧宿主继续回退令牌声明', () => {
    const current = accepted(CurrentUserSchema, {
      id: '1',
      username: 'furion',
      displayName: 'Administrator',
      email: null,
      roles: ['admin'],
      mustChangePassword: true,
    });
    expect(current.mustChangePassword).toBe(true);
    const legacy = accepted(CurrentUserSchema, {
      id: '1',
      username: 'furion',
      displayName: 'Administrator',
      email: null,
      roles: ['admin'],
    });
    expect(legacy.mustChangePassword).toBeUndefined();
  });

  it('设置写入请求体的 value 只接受字符串或 null', () => {
    expect(SettingsWriteRequestSchema.safeParse({ value: '"/api"' }).success).toBe(true);
    expect(SettingsWriteRequestSchema.safeParse({ value: null }).success).toBe(true);
    expect(SettingsWriteRequestSchema.safeParse({ value: 1 }).success).toBe(false);
    expect(SettingsWriteRequestSchema.safeParse({ value: { nested: true } }).success).toBe(false);
    expect(SettingsWriteRequestSchema.safeParse({}).success).toBe(false);
  });

  it('宿主健康响应的检查项带毫秒耗时与可空描述', () => {
    const health = accepted(HostHealthSchema, {
      instanceId: 'instance-1',
      startedAtUtc: '2026-01-01T00:00:00Z',
      status: 'healthy',
      totalDurationMs: 12.5,
      checks: [{ name: 'self', status: 'healthy', durationMs: 1.5, description: null }],
    });
    expect(health.instanceId).toBe('instance-1');
    expect(health.startedAtUtc).toBe('2026-01-01T00:00:00Z');
    expect(health.checks[0]?.durationMs).toBe(1.5);
    expect(health.checks[0]?.description).toBeNull();

    const legacy = accepted(HostHealthSchema, {
      status: 'healthy',
      totalDurationMs: 1,
      checks: [],
    });
    expect(legacy.instanceId).toBeUndefined();
    expect(legacy.startedAtUtc).toBeUndefined();
  });

  it('看门狗明细字段可缺省，旧宿主按空数组兼容', () => {
    const parsed = accepted(WatchdogSchema, {
      timeouts: [
        {
          pluginId: 'demo',
          phase: 'activate',
          timeoutMs: 1500,
          elapsedMs: 2100,
          disposition: 'canceled',
          resourcesReleased: true,
          timestampUtc: '2026-01-02T03:04:05Z',
        },
      ],
      guards: [
        {
          pluginId: 'demo',
          phase: 'activate',
          scope: 'plugin:demo',
          startedAtUtc: '2026-01-02T03:04:05Z',
          deadlineUtc: '2026-01-02T03:04:07Z',
        },
      ],
    });
    expect(parsed.timeouts?.[0]?.elapsedMs).toBe(2100);
    expect(parsed.guards?.[0]?.scope).toBe('plugin:demo');

    const legacy = accepted(WatchdogSchema, {});
    expect(legacy.timeouts).toBeUndefined();
    expect(legacy.guards).toBeUndefined();
  });
});

describe('审计契约（本期只补 schema）', () => {
  it('按后端字段名解析裸数组审计记录', () => {
    const entries = accepted(AuditEntryListSchema, [
      {
        timestampUtc: '2026-11-28T00:00:00+08:00',
        operator: 'alice',
        action: 'Plugins.Enable',
        target: 'demo',
        outcome: 'Succeeded',
        statusCode: 200,
        requestId: '0HN1',
      },
      {
        timestampUtc: '2026-11-28T00:01:00+08:00',
        operator: 'unknown',
        action: 'Plugins.Install',
        target: null,
        outcome: 'Denied',
        statusCode: 403,
        requestId: null,
      },
    ]);
    expect(entries[0]?.outcome).toBe('Succeeded');
    expect(entries[1]?.target).toBeNull();
    expect(entries[1]?.requestId).toBeNull();
  });

  it('审计 outcome 保留字符串兜底，未知结果仍可解析', () => {
    const base = {
      timestampUtc: '2026-11-28T00:00:00+08:00',
      operator: 'alice',
      action: 'Plugins.Enable',
      target: null,
      statusCode: 200,
      requestId: null,
    };
    for (const outcome of ['Succeeded', 'Denied', 'Faulted', 'Archived']) {
      expect(AuditEntryListSchema.safeParse([{ ...base, outcome }]).success).toBe(true);
    }
  });
});

describe('后端枚举本地化映射', () => {
  it('未知插件状态与槽位回退到统一的 unknown 键', () => {
    expect(pluginStateKey('enabled')).toBe('enabled');
    expect(pluginStateKey('something-new')).toBe('unknown');
    expect(pluginSlotKey('fixed')).toBe('slotFixed');
    expect(pluginSlotKey('something-new')).toBe('unknown');
  });

  it('发现状态与声明方式覆盖宿主全部取值并兜底未知', () => {
    expect(discoveryStatusKey('active')).toBe('discoveryStatusActive');
    expect(discoveryStatusKey('superseded')).toBe('discoveryStatusSuperseded');
    expect(discoveryStatusKey('failed')).toBe('discoveryStatusFailed');
    expect(discoveryStatusKey('unknown')).toBe('discoveryStatusUnknown');
    expect(discoveryStatusKey('future')).toBe('discoveryStatusUnknown');

    expect(discoveryDeclarationKey('attribute')).toBe('declarationAttribute');
    expect(discoveryDeclarationKey('interface')).toBe('declarationInterface');
    expect(discoveryDeclarationKey('manifest')).toBe('declarationManifest');
    expect(discoveryDeclarationKey('native')).toBe('declarationNative');
    expect(discoveryDeclarationKey('future')).toBe('declarationUnknown');
  });

  it('残留状态与待重启原因覆盖已知值并兜底未知', () => {
    expect(residueStatusKey('leak-suspected')).toBe('statusLeakSuspected');
    expect(residueStatusKey('whatever')).toBe('statusUnknown');
    expect(restartReasonKey('upgrade')).toBe('reasonUpgrade');
    expect(restartReasonKey('whatever')).toBe('reasonUnknown');
  });
});
