'use client';

/**
 * 根错误边界
 *
 * 该组件位于 NextIntlClientProvider 与主题样式之外，Next 会用它替换根布局。
 * 这里不使用 t()，也不依赖主题变量：
 * - 文案中英双语静态给出，英文为主语言，中文段落标注 lang；
 * - 颜色使用 CSS 系统色关键字，随系统深浅色自适应。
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
