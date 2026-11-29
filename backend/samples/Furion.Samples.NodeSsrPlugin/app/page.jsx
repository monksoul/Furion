export const dynamic = 'force-dynamic';

export default function Page() {
  return (
    <main>
      <h1>Furion Node SSR Sample</h1>
      <p>Rendered on the server at {new Date().toISOString()}.</p>
      <p>Mounted at /furion/-/sample-node-ssr through the host reverse proxy.</p>
    </main>
  );
}
