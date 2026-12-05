/** UC08: baixa um arquivo (PDF ou planilha) gerado pela API, preservando a mensagem de erro do servidor. */
export async function baixar(path: string): Promise<void> {
  const response = await fetch('/api' + path, { headers: { 'X-Gramb-Request': '1' } })
  if (!response.ok) {
    const problema = await response.json().catch(() => null)
    if (response.status === 401) window.dispatchEvent(new Event('gramb:sessao-expirada'))
    throw new Error(problema?.detail ?? 'Não foi possível gerar o arquivo (' + response.status + ').')
  }
  const nome = /filename="?([^";]+)"?/.exec(response.headers.get('Content-Disposition') ?? '')?.[1] ?? 'painel-gramb'
  const url = URL.createObjectURL(await response.blob())
  const link = Object.assign(document.createElement('a'), { href: url, download: nome })
  link.click()
  URL.revokeObjectURL(url)
}

/** Monta a query string ignorando filtros vazios. */
export const consulta = (filtros: Record<string, string | undefined>) => {
  const texto = new URLSearchParams(Object.entries(filtros).filter(([, v]) => v) as [string, string][]).toString()
  return texto ? '?' + texto : ''
}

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
