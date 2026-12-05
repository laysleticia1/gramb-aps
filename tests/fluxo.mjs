import assert from 'node:assert/strict'

const base = process.env.GRAMB_TEST_URL ?? 'http://localhost:5080'
const senha = process.env.GRAMB_DEMO_PASSWORD
assert.ok(senha, 'Configure GRAMB_DEMO_PASSWORD e use um banco fictício exclusivo de testes.')

function cliente() {
  let cookie = ''
  return async (path, body, esperado = 200) => {
    const r = await fetch(base + '/api' + path, {
      method: body === undefined ? 'GET' : 'POST',
      headers: { cookie, 'X-Gramb-Request': '1', 'Content-Type': 'application/json' },
      body: body === undefined ? undefined : JSON.stringify(body),
    })
    const emitido = r.headers.get('set-cookie')
    if (emitido) cookie = emitido.split(';')[0]
    const texto = await r.text()
    assert.ok([esperado].flat().includes(r.status), path + ' retornou ' + r.status + ': ' + texto)
    return { status: r.status, dados: texto ? JSON.parse(texto) : undefined }
  }
}

const sms = cliente()
const medico = cliente()
const gestor = cliente()
await cliente()('/fila', undefined, 401)
await sms('/autenticacao/entrar', { login: 'sms', senha })
await medico('/autenticacao/entrar', { login: 'medico', senha })
await gestor('/autenticacao/entrar', { login: 'gestor', senha })
await sms('/avaliacoes', undefined, 403)

const { dados: catalogo } = await sms('/solicitacoes/catalogo')
const { dados: vagas } = await sms('/agendas?apenasLivres=true')
assert.ok(catalogo.pacientes.length >= 2 && vagas.length > 0, 'A carga de demonstração deve estar disponível.')
const vaga = vagas[0]
const item = vaga.itemId
const { dados: { cotas } } = await sms('/cotas')
const itemNome = catalogo.itens.find(x => x.id === item).nome
const competencia = new Intl.DateTimeFormat('fr-CA', {
  timeZone: 'America/Recife', year: 'numeric', month: '2-digit',
}).formatToParts(new Date(vaga.horario))
const mes = competencia.find(p => p.type === 'month').value
const ano = competencia.find(p => p.type === 'year').value
const consultarCota = linhas => linhas.find(x => x.item === itemNome && x.competencia === ano + '-' + mes + '-01')
const saldoInicial = consultarCota(cotas).saldo
assert.ok(saldoInicial > 0)
const criar = async (paciente, prioridade) => (await sms('/solicitacoes', {
  pacienteId: paciente.id, itemId: item, prioridade, justificativa: 'Teste de integração',
  dadosClinicos: 'Exemplo fictício', confirmarDuplicidade: true,
})).dados.id

const primeiro = await criar(catalogo.pacientes[0], 3)
const segundo = await criar(catalogo.pacientes[1], 2)
await medico('/avaliacoes/' + segundo, { destino: 'Retornada', motivo: 'Acrescentar dados fictícios.' }, 204)
await sms('/solicitacoes/' + segundo + '/ajustar', {
  justificativa: 'Teste de integração', dadosClinicos: 'Exemplo fictício complementado',
}, 204)
for (const id of [primeiro, segundo]) await medico('/avaliacoes/' + id, { destino: 'Autorizada' }, 204)
const { dados: fila } = await sms('/fila?item=' + item)
const autorizacao = id => fila.find(x => x.solicitacaoId === id).autorizadaEm
assert.ok(fila.findIndex(x => x.solicitacaoId === primeiro) < fila.findIndex(x => x.solicitacaoId === segundo))
await sms('/marcacoes', { solicitacaoId: segundo, vagaId: vaga.id }, 422)
const tentativas = await Promise.all([primeiro, segundo].map(solicitacaoId => sms('/marcacoes', {
  solicitacaoId, vagaId: vaga.id, motivo: 'Concorrência em demonstração',
}, [200, 409, 422])))
assert.equal(tentativas.filter(x => x.status === 200).length, 1)
const comprovante = tentativas.find(x => x.status === 200).dados
const vencedor = tentativas[0].status === 200 ? primeiro : segundo
assert.equal((await sms('/comprovantes?id=' + comprovante.id)).dados[0].id, comprovante.id)
assert.equal(consultarCota((await sms('/cotas')).dados.cotas).saldo, saldoInicial - 1)
assert.ok(['Pendente', 'Enviado', 'Falhou'].includes(comprovante.sincronizacao), 'UC31: estado de sincronização visível')
await sms('/marcacoes/' + comprovante.id + '/desmarcar', { motivo: 'Teste de devolução' }, 204)
assert.equal(consultarCota((await sms('/cotas')).dados.cotas).saldo, saldoInicial)
const { dados: filaFinal } = await sms('/fila?item=' + item)
assert.equal(filaFinal.find(x => x.solicitacaoId === vencedor).autorizadaEm, autorizacao(vencedor))
assert.ok((await sms('/agendas?apenasLivres=true')).dados.some(x => x.id === vaga.id))
// Painel (UC01–UC07, UC11–UC13): só agregados, escopo por perfil e limiares auditados.
const painel = (await gestor('/painel')).dados
assert.ok(painel.indicadores.length > 0 && painel.total.oferta === painel.indicadores.reduce((n, x) => n + x.oferta, 0))
assert.ok(painel.indicadores.every(x => !('paciente' in x)), 'RNF04: painel sem dado de paciente')
const opcoes = (await gestor('/painel/opcoes')).dados
assert.ok(opcoes.geres.length >= 2 && opcoes.competencias.length > 1, 'Histórico e duas Geres fictícias')
assert.ok((await gestor('/painel/historico?item=' + item)).dados.meses.length > 1)
assert.ok((await gestor('/painel/medias-fila?item=' + item)).dados.meses > 0)
assert.ok((await gestor('/painel/oferta-territorial')).dados.regioes.length >= 2)
assert.ok((await gestor('/painel/perdas')).dados.linhas.length > 0)
assert.ok((await gestor('/diagnostico')).dados.indicadores.some(x => x.faixa !== null))
assert.ok(Array.isArray((await gestor('/alertas')).dados.alertas))
const geres = cliente()
await geres('/autenticacao/entrar', { login: 'geres', senha })
assert.ok((await geres('/painel')).dados.indicadores.every(x => x.geres === 'Geres Demonstração'), 'UC02 A1: só a região')
await geres('/painel?geres=' + encodeURIComponent('Geres Demonstração II'), undefined, 403)
await geres('/limiares', { ocupacaoMinima: 0.6, coberturaMaxima: 1.2 }, 403)
await gestor('/limiares', { ocupacaoMinima: 0.7, coberturaMaxima: 9 }, 422)
assert.equal((await gestor('/limiares', { ocupacaoMinima: 0.65, coberturaMaxima: 1.25 })).dados.ocupacaoMinima, 0.65)
assert.equal((await gestor('/limiares', { restaurarPadroes: true })).dados.coberturaMaxima, 1.3)
await sms('/painel', undefined, 403)
await sms('/autenticacao/sair', {}, 204)
await sms('/autenticacao/sessao', undefined, 401)
console.log('Fluxo validado: autenticação, autorização, carga, solicitação, avaliação, fila, corrida pela vaga, comprovante,' +
  ' sincronização, desmarcação, painel, escopo territorial e limiares.')

