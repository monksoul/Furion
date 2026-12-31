import type { Page } from '@playwright/test';

export const currentUserFixture = {
  id: '1',
  username: 'furion',
  displayName: 'Furion Admin',
  email: 'admin@example.com',
  roles: ['admin'],
  mustChangePassword: false,
} as const;

const DEFAULT_PERMISSIONS = [
  'furion-sandbox.plugins.view',
  'furion-sandbox.plugins.manage',
  'furion-sandbox.health.view',
  'furion-sandbox.observability.view',
  'furion-sandbox.settings.view',
  'furion-sandbox.settings.manage',
  'furion-sandbox.host.restart',
  'furion-sandbox.access.view',
  'furion-sandbox.access.manage',
  'furion-sandbox.audits.view',
];

export function mockAccessToken(permissions: string[] = DEFAULT_PERMISSIONS): string {
  const payload = {
    sub: '1',
    tenant_id: 'default',
    'furion:permission': permissions,
  };
  const encoded = Buffer.from(JSON.stringify(payload)).toString('base64url');
  return encoded + '.' + encoded + '.mock-signature';
}

const now = '2026-01-02T03:04:05Z';

const hostMonitorFixture = {
  systemInfo: {
    operatingSystem: 'Ubuntu 24.04 LTS',
    architecture: 'X64',
    hostName: 'prod-host',
    is64BitOperatingSystem: true,
    environment: 'Production',
    dotNetVersion: '11.0.0',
    runtime: '.NET 11.0.0',
    runtimeIdentifier: 'linux-x64',
    uptimeSeconds: 277620,
    kernelVersion: '6.8.0-45-generic',
    timeZone: { id: 'Asia/Shanghai', displayName: 'China Standard Time', utcOffset: '+08:00' },
  },
  applicationInfo: {
    version: '6.0.0-preview.42+build.1',
    processPath: '/srv/furion/host',
    baseDirectory: '/srv/furion/',
    startedAtUtc: '2026-01-01T00:00:00Z',
    uptimeSeconds: 90061,
    processId: 4321,
    processCpuUsagePercent: 3.7,
    processWorkingSetBytes: 268435456,
    processDiskReadBytesPerSecond: 1024,
    processDiskWriteBytesPerSecond: 512,
    localAddresses: [{ address: '192.168.1.5', family: 'IPv4', interfaceName: 'eth0', isLoopback: false }],
    listeningAddresses: ['http://0.0.0.0:5120'],
    timeZone: { id: 'Asia/Shanghai', displayName: 'China Standard Time', utcOffset: '+08:00' },
  },
  hardware: {
    logicalProcessors: 16,
    physicalCores: 8,
    processCount: 371,
    totalMemoryBytes: 17179869184,
    usedMemoryBytes: 8589934592,
    availableMemoryBytes: 8589934592,
    memoryUsagePercent: 50,
    cpuUsagePercent: 12.5,
    diskReadBytesPerSecond: 2048,
    diskWriteBytesPerSecond: 1024,
    disks: [
      {
        name: '/dev/sda1',
        mountPoint: '/',
        fileSystem: 'ext4',
        driveType: 'Fixed',
        totalBytes: 107374182400,
        usedBytes: 64424509440,
        availableBytes: 42949672960,
        usagePercent: 60,
      },
    ],
    sampledAtUtc: now,
  },
  trend: {
    intervalSeconds: 2,
    capacity: 60,
    samples: [
      {
        timestampUtc: '2026-01-02T03:04:03Z',
        cpuUsagePercent: 10,
        memoryUsagePercent: 49,
        memoryUsedBytes: 8589934592,
        memoryTotalBytes: 17179869184,
      },
      {
        timestampUtc: now,
        cpuUsagePercent: 12.5,
        memoryUsagePercent: 50,
        memoryUsedBytes: 8589934592,
        memoryTotalBytes: 17179869184,
      },
    ],
  },
};

const api: Array<[string, unknown]> = [
  ['/host/monitor', hostMonitorFixture],
  [
    '/auth/providers',
    [{ pluginId: 'furion-identity', displayName: 'Furion Identity', supportsChallenge: false, supportsSetup: true }],
  ],
  ['/furion-identity/setup/status', { initialized: true, setupRequired: false, setupAvailable: false }],
  [
    '/auth/furion-identity/refresh',
    { accessToken: mockAccessToken(), refreshToken: 'mock-refresh', accessTokenExpiresAtUtc: '2026-12-31T00:00:00Z' },
  ],
  [
    '/frontend',
    {
      apiPrefix: '/furion',
      brainVersion: '6.0.0',
      plugins: [
        {
          pluginId: 'demo',
          version: '1.0.0',
          name: 'Demo',
          description: '示例插件',
          assetsBase: '/furion/demo',
          frontend: { path: 'wwwroot', entry: 'index.html', basePath: null, cachePolicy: 'default' },
        },
      ],
    },
  ],
  ['/auth/me', currentUserFixture],
  [
    '/plugins',
    {
      items: [
        {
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
          dependents: ['furion-identity'],
          installedAtUtc: now,
          tags: [],
        },
        {
          pluginId: 'furion-identity',
          name: 'Identity',
          version: '1.0.0',
          state: 'enabled',
          source: 'installed',
          slot: 'plugin',
          shape: 'inProcess',
          system: true,
          iconUrl: null,
          publicPath: '/furion/furion-identity',
          dependents: [],
          installedAtUtc: now,
          tags: [],
        },
      ],
    },
  ],
  [
    '/plugins/demo',
    {
      identity: {
        pluginId: 'demo',
        name: 'Demo',
        version: '1.0.0',
        state: 'enabled',
        source: 'installed',
        failure: null,
        trustStatus: 'trusted',
        installedAtUtc: now,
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
        shape: 'inProcess',
        slot: 'plugin',
        entry: 'Demo.dll',
        system: false,
        hasFrontend: false,
        hasProcess: false,
        targetFrameworks: ['net11.0'],
        sharedContracts: [],
        hostAssemblies: [],
        administrationContracts: ['Furion.Sandbox.Contracts.IPluginManagement'],
      },
      dependencies: [],
      dependents: ['furion-identity'],
      nugetPackages: {},
      endpoints: [
        {
          method: 'GET',
          path: '/hello',
          permission: null,
          anonymous: false,
          description: 'Greets the caller.',
        },
      ],
      signature: { signed: false, signer: null, fingerprint: null, signedAt: null },
      licensing: { required: true },
      documents: {
        readme: '# Demo plugin\n\nA sample plugin used by console fixtures.',
        license: 'MIT License',
        changelog: null,
      },
    },
  ],
  [
    '/plugins/demo/health',
    {
      pluginId: 'demo',
      status: 'healthy',
      checkedAtUtc: now,
      checks: [{ name: 'demo-check', status: 'healthy', description: null, durationMs: 1.2, kernel: false }],
    },
  ],
  [
    '/plugins/furion-identity/health',
    {
      pluginId: 'furion-identity',
      status: 'unhealthy',
      checkedAtUtc: now,
      checks: [
        {
          name: 'token-store',
          status: 'unhealthy',
          description: 'token store unreachable',
          durationMs: 4.2,
          kernel: false,
        },
        { name: 'self', status: 'healthy', description: null, durationMs: 0.6, kernel: true },
      ],
    },
  ],
  ['/plugins/pending-restarts', [{ pluginId: 'staged-plugin', version: '1.0.0', reason: 'upgrade' }]],
  ['/plugins/pending-cleanup', []],
  ['/plugins/cleanup-dead-letters', [{ pluginId: 'ghost-plugin', attempts: 3 }]],
  [
    '/plugins/residue',
    [
      { pluginId: 'demo', status: 'restart-pending', checkedAtUtc: now, staleBackup: false },
      { pluginId: 'furion-identity', status: 'clean', checkedAtUtc: now, staleBackup: true },
    ],
  ],
  [
    '/plugins/audits',
    [
      {
        timestampUtc: now,
        operator: 'furion',
        action: 'Plugins.Enable',
        target: 'demo',
        outcome: 'Succeeded',
        statusCode: 200,
        requestId: '0HN7A1B2C3D4E:00000001',
      },
      {
        timestampUtc: now,
        operator: 'furion',
        action: 'Plugins.Disable',
        target: 'demo',
        outcome: 'Denied',
        statusCode: 403,
        requestId: '0HN7A1B2C3D4E:00000002',
      },
      {
        timestampUtc: now,
        operator: 'furion',
        action: 'Host.Restart',
        target: null,
        outcome: 'Faulted',
        statusCode: 202,
        requestId: '0HN7A1B2C3D4E:00000003',
      },
    ],
  ],
  ['/plugins/trusted-authors', []],
  ['/host/restart', { restarted: true, failureReason: null, handoverCommitted: false }],
  [
    '/health',
    {
      instanceId: 'instance-demo-1',
      startedAtUtc: now,
      status: 'healthy',
      totalDurationMs: 2.3,
      checks: [{ name: 'self', status: 'healthy', durationMs: 1.1, description: null }],
    },
  ],
  [
    '/health/plugins',
    {
      items: [
        { pluginId: 'demo', status: 'healthy', checkedAtUtc: now, checks: [] },
        {
          pluginId: 'furion-identity',
          status: 'unhealthy',
          checkedAtUtc: now,
          checks: [
            {
              name: 'token-store',
              status: 'unhealthy',
              description: 'token store unreachable',
              durationMs: 4.2,
              kernel: false,
            },
          ],
        },
      ],
    },
  ],
  [
    '/observability/events',
    {
      items: [
        {
          timestampUtc: now,
          pluginId: 'demo',
          targetPluginId: null,
          eventType: 'Demo.Event',
          level: 'information',
          message: '示例事件',
          data: '{"ok":true}',
        },
      ],
      total: 1,
      page: 1,
      pageSize: 20,
      plugins: ['demo', 'brain'],
      captureEnabled: true,
    },
  ],
  [
    '/observability/logs',
    {
      items: [{ timestampUtc: now, level: 'information', category: 'Demo', message: '示例日志', exception: null }],
      total: 1,
      page: 1,
      pageSize: 20,
    },
  ],
  [
    '/observability/discovery',
    {
      summary: { total: 1, active: 1, superseded: 0, failed: 0, generatedAtUtc: now },
      items: [
        {
          pluginId: 'demo',
          family: 'demo',
          contractTypeName: 'Demo.IContract',
          implementationTypeName: 'Demo.Impl',
          sourceAssembly: 'Demo',
          declarationKind: 'module',
          status: 'active',
          failureCode: null,
          timestampUtc: now,
        },
      ],
    },
  ],
  [
    '/observability/metrics',
    {
      eventDelivery: { published: 3, delivered: 3, failed: 0, canceled: 0, handlers: 1, partitions: 1 },
      buffers: { events: 1, logs: 1 },
      watchdog: { timeouts: 1, activeGuards: 1 },
    },
  ],
  [
    '/observability/watchdog',
    {
      timeouts: [
        {
          pluginId: 'demo',
          phase: 'activate',
          timeoutMs: 1500,
          elapsedMs: 2100,
          disposition: 'canceled',
          resourcesReleased: true,
          timestampUtc: now,
        },
      ],
      guards: [
        {
          pluginId: 'demo',
          phase: 'activate',
          scope: 'plugin:demo',
          startedAtUtc: now,
          deadlineUtc: '2026-01-02T03:04:07Z',
        },
      ],
    },
  ],
  [
    '/frontend/scripts',
    {
      items: [
        {
          title: '站点统计',
          targetPluginId: null,
          placement: 'head',
          content: '<script>window.__demo = 1</script>',
        },
      ],
      storage: 'file',
    },
  ],
  [
    '/settings',
    {
      entries: [
        {
          key: 'Furion:PluginHost:InstallDirectory',
          value: 'furion-plugins',
          provider: 'JsonConfigurationProvider',
          isSecret: false,
          isOverridden: true,
          origin: '/srv/furion/appsettings.json',
        },
        {
          key: 'Logging:LogLevel:Default',
          value: 'Information',
          provider: 'EnvironmentVariables',
          isSecret: false,
          isOverridden: false,
          origin: 'FURION_LOGGING__LOGLEVEL__DEFAULT',
        },
      ],
      storage: 'file',
    },
  ],
  ['/apps/settings', { pinnedPluginIds: [], groups: [], ungroupedPluginIds: [], aliases: {} }],
  ['/host/composition', { modules: [], services: [] }],
  ['/access', { available: true, providerPluginId: 'furion-identity' }],
  ['/access/permissions', []],
  ['/access/users', []],
  ['/access/roles', []],
  [
    '/plugins/demo/configuration',
    { pluginId: 'demo', json: '{\n  "Enabled": true\n}', secretKeys: [], storage: 'file' },
  ],
  [
    '/plugins/demo/process',
    {
      pluginId: 'demo',
      processId: 4321,
      startedAtUtc: now,
      uptimeSeconds: 120,
      cpuUsagePercent: 1.5,
      workingSetBytes: 1048576,
      diskReadBytesPerSecond: null,
      diskWriteBytesPerSecond: null,
    },
  ],
];

export type UploadScenario = 'ok' | 'trust-denied' | 'identity-denied' | 'too-large';

export interface MockConsoleOptions {
  authenticated?: boolean;
  permissions?: string[];
  upload?: UploadScenario;
}

export async function mockConsole(page: Page, options: MockConsoleOptions = {}): Promise<void> {
  if (options.authenticated !== false) {
    await page.addInitScript(() => {
      window.localStorage.setItem('furion.sandbox.refresh', 'mock-refresh');
      window.localStorage.setItem('furion.sandbox.provider', 'furion-identity');
    });
  }
  const token = mockAccessToken(options.permissions ?? DEFAULT_PERMISSIONS);
  const upload = options.upload ?? 'ok';
  await page.route('**/furion/**', async (route) => {
    const request = route.request();
    const url = new URL(request.url());
    if (
      url.pathname.includes('/_next') ||
      url.pathname.endsWith('.js') ||
      url.pathname.endsWith('.css') ||
      url.pathname.endsWith('.svg')
    ) {
      await route.continue();
      return;
    }
    if (url.pathname === '/furion/auth/furion-identity/refresh') {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          accessToken: token,
          refreshToken: 'mock-refresh',
          accessTokenExpiresAtUtc: '2026-12-31T00:00:00Z',
        }),
      });
      return;
    }
    if (
      request.method() === 'POST' &&
      (url.pathname === '/furion/plugins' || url.pathname === '/furion/plugins/upgrade')
    ) {
      if (upload === 'too-large') {
        await route.fulfill({ status: 413, contentType: 'text/plain', body: 'The package exceeds the host limit.' });
        return;
      }
      const isRetry =
        url.searchParams.get('approve') === 'true' || url.searchParams.get('overrideReservedIdentity') === 'true';
      if (upload === 'trust-denied' && !isRetry) {
        await route.fulfill({
          status: 409,
          contentType: 'application/json',
          body: JSON.stringify({
            pluginId: 'demo',
            fingerprint: 'A'.repeat(64),
            signer: 'Furion',
            code: 'plugin.trust_untrusted',
            message: 'The package signature is not trusted.',
          }),
        });
        return;
      }
      if (upload === 'identity-denied' && !isRetry) {
        await route.fulfill({
          status: 409,
          contentType: 'application/json',
          body: JSON.stringify({
            pluginId: 'demo',
            reason: 'reservedPrefix',
            code: 'plugin.id_reserved',
            message: 'The plugin uses a reserved identity.',
          }),
        });
        return;
      }
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({ plugins: ['demo'], state: 'completed' }),
      });
      return;
    }
    const match = api.find(([suffix]) => url.pathname === '/furion' + suffix);
    if (match) {
      await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(match[1]) });
      return;
    }
    await route.continue();
  });
}

export type SetupInitializeScenario = 'ok' | 'token-invalid';

export interface MockSetupOptions {
  setupRequired?: boolean;
  setupAvailable?: boolean;
  initialize?: SetupInitializeScenario;
}

export async function mockSetup(page: Page, options: MockSetupOptions = {}): Promise<void> {
  let initialized = options.setupRequired !== true;
  let setupRequired = options.setupRequired === true;
  let setupAvailable = options.setupAvailable === true;
  const initialize = options.initialize ?? 'ok';
  await page.route('**/furion/*/setup/status', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({ initialized, setupRequired, setupAvailable }),
    });
  });
  await page.route('**/furion/*/setup/initialize', async (route) => {
    if (initialize === 'token-invalid') {
      await route.fulfill({
        status: 403,
        contentType: 'application/problem+json',
        body: JSON.stringify({
          type: 'https://httpstatuses.io/403',
          title: 'Forbidden',
          status: 403,
          code: 'furion-identity.setup.token_invalid',
          detail: 'The setup token is invalid or expired.',
          details: { field: 'token' },
        }),
      });
      return;
    }
    initialized = true;
    setupRequired = false;
    setupAvailable = false;
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({ userId: 1, username: 'furion' }),
    });
  });
}
