export async function api<T>(path: string, corpo?: unknown, signal?: AbortSignal): Promise<T> {
  const response = await fetch('/api' + path, {
    signal,
    method: corpo === undefined ? 'GET' : 'POST',
    headers: { 'Content-Type': 'application/json', 'X-Gramb-Request': '1' },
    body: corpo === undefined ? undefined : JSON.stringify(corpo),
  })
  if (!response.ok) {
    const problema = await response.json().catch(() => null)
    if (response.status === 401 && !path.startsWith('/autenticacao'))
      window.dispatchEvent(new Event('gramb:sessao-expirada'))
    throw new Error(problema?.detail ?? (response.status === 401
      ? 'Credenciais inválidas ou sessão expirada.'
      : 'Não foi possível concluir a operação (' + response.status + ').'))
  }
  return response.status === 204 ? undefined as T : response.json()
}
