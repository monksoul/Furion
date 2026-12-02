'use client';

/**
 * 根错误边界
 *
 * 不用 `t()` 与主题变量：文案中英双语静态写出，颜色用 CSS 系统色
 */
export default function GlobalError({ reset }: { error: Error & { digest?: string }; reset: () => void }) {
  return (
    <html lang="en">
      <body style={{ fontFamily: 'system-ui, sans-serif', background: 'Canvas', color: 'CanvasText', margin: 0 }}>
        <main style={{ maxWidth: 560, margin: '0 auto', padding: 24 }}>
          <h1 style={{ fontSize: 24, marginBottom: 8 }}>Furion Sandbox</h1>
          <p style={{ margin: '0 0 16px', lineHeight: 1.6 }}>
            The console failed to start. Reload the page or contact the host administrator.
            <br />
            <span lang="zh-CN">控制台未能启动，请刷新页面或联系宿主管理员。</span>
          </p>
          <button
            type="button"
            onClick={reset}
            style={{
              minHeight: 44,
              padding: '8px 16px',
              borderRadius: 8,
              border: '1px solid ButtonBorder',
              background: 'ButtonFace',
              color: 'ButtonText',
              cursor: 'pointer'
            }}
          >
            Retry / 重试
          </button>
        </main>
      </body>
    </html>
  );
}
