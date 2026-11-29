export const dynamic = 'force-dynamic';

export default function Page() {
  const renderedAt = new Date().toISOString();

  return (
    <main>
      <h1>Furion Next SSR Fixture</h1>
      <p data-testid="ssr-marker">rendered-at:{renderedAt}</p>
    </main>
  );
}
