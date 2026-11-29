// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

// 根级 404 兜底页
//
// 静态导出下根 404 无法感知语言与挂载前缀，本页不依赖任何 Provider、
// 不引用外部资源，内联主题脚本与返回链接由页面自带脚本推导。
// 文案同时给出中文与英文，未知语言时两种语言都显示。

/** 首屏主题脚本：与其它页面共用同一本地存储键，404 页也遵守已保存的主题。 */
const THEME_SCRIPT = `(function(){try{var mode=localStorage.getItem('furion.sandbox.theme')||'system';var root=document.documentElement;if(mode==='light'||mode==='dark'){root.setAttribute('data-theme',mode);}root.setAttribute('data-astryx-theme','neutral');}catch(error){}})();`;

/** 返回链接脚本：从当前地址推导管理控制台前缀与语言，未知时回退到根路径。 */
const NAV_SCRIPT = `(function(){try{var path=window.location.pathname;var locales=['zh-CN','en'];var locale=null;for(var index=0;index<locales.length;index+=1){if(path.indexOf('/'+locales[index]+'/')>=0){locale=locales[index];break;}}if(!locale){var stored=localStorage.getItem('furion.sandbox.locale');if(stored==='zh-CN'||stored==='en'){locale=stored;}else{locale=(navigator.language||'en').toLowerCase().indexOf('zh')===0?'zh-CN':'en';}}var base='/';if(locale!==null){var marker='/'+locale+'/';var position=path.indexOf(marker);if(position>0){base=path.slice(0,position+1);}else if(path.length>1){var first=path.split('/');if(first.length>1&&first[1].length>0){base='/'+first[1]+'/';}}}var overview=document.getElementById('not-found-overview');var login=document.getElementById('not-found-login');if(overview){overview.setAttribute('href',base+locale+'/overview/');}if(login){login.setAttribute('href',base+locale+'/login/');}}catch(error){}})();`;

/**
 * 根级未找到页面
 *
 * @returns 自带 html 与 body 的 404 文档
 */
export default function GlobalNotFound() {
  return (
    <html lang="zh-CN" data-astryx-theme="neutral" suppressHydrationWarning>
      <head>
        <meta name="robots" content="noindex" />
        <title>404 · Furion Sandbox</title>
        <style>{`
          :root{color-scheme:light dark;font-family:system-ui,-apple-system,"Segoe UI",Roboto,"Helvetica Neue",Arial,"Noto Sans SC",sans-serif;}
          html[data-theme="light"]{color-scheme:light;}
          html[data-theme="dark"]{color-scheme:dark;}
          *{box-sizing:border-box;}
          body{margin:0;min-height:100vh;display:flex;align-items:center;justify-content:center;background:Canvas;color:CanvasText;padding:24px;}
          main{width:100%;max-width:560px;display:flex;flex-direction:column;gap:16px;}
          .brand{font-size:13px;letter-spacing:.08em;text-transform:uppercase;color:GrayText;}
          .code{font-size:12px;font-weight:600;color:GrayText;}
          h1{font-size:24px;line-height:1.25;margin:0;}
          p{margin:0;font-size:14px;line-height:1.6;color:CanvasText;}
          .secondary{color:GrayText;}
          .actions{display:flex;flex-wrap:wrap;gap:8px;margin-top:8px;}
          a{display:inline-flex;align-items:center;justify-content:center;min-height:44px;padding:0 16px;border-radius:8px;border:1px solid ButtonBorder;color:ButtonText;background:ButtonFace;text-decoration:none;font-size:14px;font-weight:600;}
          a.primary{background:ButtonText;color:ButtonFace;border-color:ButtonText;}
          a:focus-visible{outline:2px solid Highlight;outline-offset:2px;}
        `}</style>
        <script>{THEME_SCRIPT}</script>
      </head>
      <body>
        <main>
          <span className="brand">Furion Sandbox</span>
          <span className="code">404</span>
          <h1>
            页面不存在
            <span lang="en" style={{ display: 'block', fontSize: '16px', fontWeight: 500, marginTop: '4px' }}>Page not found</span>
          </h1>
          <p lang="zh-CN">该地址没有对应的控制台页面。检查链接，或返回控制台继续操作。</p>
          <p lang="en" className="secondary">No console page matches this address. Check the link or return to the console.</p>
          <div className="actions">
            <a id="not-found-overview" className="primary" href="../overview/">返回控制台</a>
            <a id="not-found-login" href="../login/">重新登录</a>
          </div>
        </main>
        <script>{NAV_SCRIPT}</script>
      </body>
    </html>
  );
}
