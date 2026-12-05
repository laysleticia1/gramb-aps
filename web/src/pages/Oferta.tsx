import { useState } from 'react'
import { Aviso, Tabela, formatarData, useDados, type Catalogo, type Vaga } from '../components/dados'

type Indicador = { item: string; unidade: string; geres: string; oferta: number; ocupacao: number;
  fila: number; faltas: number; vagasLivres: number; taxaOcupacao: number | null }
type Painel = { ultimaCarga: string | null; desatualizado: boolean; indicadores: Indicador[] }

export function PainelPage() {
  const [filtro, setFiltro] = useState('')
  const { dados: catalogo } = useDados<Catalogo>('/solicitacoes/catalogo')
  const { dados, erro, recarregar } = useDados<Painel>('/painel?item=' + filtro)
  const linhas = dados?.indicadores
  const totais = [
    ['Vagas ofertadas', linhas?.reduce((n, x) => n + x.oferta, 0)],
    ['Vagas livres no período', linhas?.reduce((n, x) => n + x.vagasLivres, 0)],
    ['Aguardando marcação', linhas?.reduce((n, x) => n + x.fila, 0)],
    ['Não comparecimentos', linhas?.reduce((n, x) => n + x.faltas, 0)],
  ]
  return <>
    <h1>Painel de regulação</h1>
    <p className="subtitulo">Oferta ambulatorial e fila por especialidade.</p>
    <Aviso erro={erro} />
    <div className="cards">{totais.map(([nome, valor]) => <article key={nome}><span>{nome}</span><strong>{valor ?? '—'}</strong></article>)}</div>
    <section>
      <div className="barra"><div><h2>Oferta por especialidade</h2>
        <p className="subtitulo">{dados?.ultimaCarga ? 'Última carga ' + formatarData(dados.ultimaCarga) : 'Aguardando carga'}
          {dados?.desatualizado ? ' · Dados desatualizados' : ''}</p></div>
        <label>Especialidade<select value={filtro} onChange={e => setFiltro(e.target.value)}><option value="">Todas</option>
          {catalogo?.itens.map(item => <option value={item.id} key={item.id}>{item.nome}</option>)}</select></label>
        <button className="secundario" onClick={recarregar}>Atualizar</button>
      </div>
      {!erro && <Tabela colunas={['Especialidade', 'Unidade', 'Oferta', 'Ocupação', 'Fila']}
        linhas={linhas?.map(x => [x.item, x.unidade, x.oferta, x.taxaOcupacao === null ? 'N/A' :
          x.taxaOcupacao.toLocaleString('pt-BR', { style: 'percent' }), x.fila])} />}
    </section>
  </>
}

export function AgendasPage() {
  const [livres, setLivres] = useState(false)
  const { dados, erro } = useDados<Vaga[]>('/agendas?apenasLivres=' + livres)
  return <><h1>Agendas</h1><section>
    <label className="check"><input type="checkbox" checked={livres} onChange={e => setLivres(e.target.checked)} />Somente vagas livres</label>
    <Aviso erro={erro} />{!erro && <Tabela colunas={['Especialidade', 'Unidade', 'Horário', 'Situação']}
      linhas={dados?.map(x => [x.item, x.unidade, formatarData(x.horario), x.ocupada ? 'Ocupada' : 'Livre'])} />}
  </section></>
}

type Cota = { item: string; municipio: string | null; geres: string; competencia: string; quantidade: number; usadas: number; saldo: number }

export function ConsultaDeCotasPage() {
  const { dados, erro } = useDados<Cota[]>('/cotas')
  const [filtro, setFiltro] = useState('')
  return <><h1>Cotas</h1><section><label>Filtrar por especialidade<input value={filtro} onChange={e => setFiltro(e.target.value)} /></label>
    <Aviso erro={erro} />{!erro && <Tabela colunas={['Especialidade', 'Território', 'Competência', 'Cota', 'Utilizadas', 'Saldo']}
      linhas={dados?.filter(x => x.item.toLocaleLowerCase().includes(filtro.toLocaleLowerCase()))
        .map(x => [x.item, x.municipio ?? x.geres, x.competencia.slice(0, 7), x.quantidade, x.usadas, x.saldo])} />}
  </section></>
}
