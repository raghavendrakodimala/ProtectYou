import { expect, test, LD20_CSP } from './fixtures';

/**
 * AUTH-NONAPI browser cases (SAR-3-02 option b; SEC-03, SEC-04; code audit T3.03 call 7).
 * No token is sent in any request here.
 */
test.describe('non-API endpoints on the Demo host', () => {
  test('the root and a deep link serve index.html with the LD-20 CSP', async ({ request }) => {
    for (const path of ['/', '/claims/UK-MOT-000123']) {
      const response = await request.get(path);
      expect(response.status(), path).toBe(200);
      expect(response.headers()['content-type'], path).toContain('text/html');
      expect(response.headers()['content-security-policy'], path).toBe(LD20_CSP);
      expect(await response.text(), path).toContain('<app-root');
    }
  });

  test('a static bundle is served without a token', async ({ request }) => {
    const index = await (await request.get('/')).text();
    const bundle = /<script[^>]+src="([^"]+\.js)"/.exec(index)?.[1];
    expect(bundle, 'index.html references a script bundle').toBeTruthy();
    const response = await request.get(bundle!);
    expect(response.status()).toBe(200);
    expect(response.headers()['content-type']).toMatch(/javascript/);
  });

  test('an unknown /api path is a 404 ProblemDetails, not index.html', async ({ request }) => {
    const response = await request.get('/api/unknown');
    expect(response.status()).toBe(404);
    expect(response.headers()['content-type']).toContain('application/problem+json');
    const body = (await response.json()) as { status: number; code?: string };
    expect(body.status).toBe(404);
    expect(JSON.stringify(body)).toContain('ROUTE_NOT_FOUND');
  });

  test('a deep link opened in the browser without a token lands on sign-in with no CSP violation', async ({
    page,
    csp,
  }) => {
    await page.goto('/claims/UK-MOT-000123');
    await expect(page).toHaveURL(/\/sign-in/);
    expect(await csp.violations()).toEqual([]);
  });
});
