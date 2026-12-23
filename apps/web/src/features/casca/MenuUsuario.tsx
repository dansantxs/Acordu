import { useMutation } from '@tanstack/react-query'
import { useNavigate } from '@tanstack/react-router'
import { useState } from 'react'
import { Button, Header, Menu, MenuItem, MenuSection, MenuTrigger, Popover, Separator } from 'react-aria-components'
import { JanelaSugestao } from '@/features/sugestoes/JanelaSugestao'
import { useInstalacao } from '@/shared/app/instalacao'
import { avisarErro } from '@/shared/avisos/avisos'
import { sair, trocarEmpresa } from '@/shared/sessao/acoes'
import type { Perfil } from '@/shared/sessao/perfil'
import { COUROS, couroAtual, escolherCouro, escolherTema, temaAtual, type Couro, type Tema } from '@/shared/tema/tema'

const titulo = 'px-3 pt-2 pb-1 text-xs font-semibold text-suave'
const separador = 'my-1 border-t border-linha'
const item =
    'group flex cursor-default items-center justify-between gap-3 rounded-couro px-3 py-2 text-sm outline-none data-[focused]:bg-trilho data-[disabled]:text-suave'

/**
 * Pé da capa: quem está usando e em qual empresa. Blocos por tipo: troca de empresa; conta (Minha conta, sugerir
 * melhoria); aparência (tema como interruptor, couro como bolinhas numa linha); instalar e sair.
 */
export function MenuUsuario({ perfil }: { perfil: Perfil }) {
    const navegar = useNavigate()
    const [tema, setTema] = useState<Tema>(temaAtual)
    const [couro, setCouro] = useState<Couro>(couroAtual)
    const troca = useMutation({ mutationFn: trocarEmpresa, onError: avisarErro })
    const outras = perfil.tenants.filter((t) => t.id !== perfil.tenant.id)
    const instalacao = useInstalacao()
    const [sugerindo, setSugerindo] = useState(false)

    return (
        <>
            <MenuTrigger>
                <Button className="flex w-full flex-col items-start gap-0.5 rounded-couro px-2 py-2 text-left hover:bg-lateral-ativo">
                    <span className="text-sm font-semibold">{perfil.nome}</span>
                    <span className="text-xs text-lateral-suave">
                        {perfil.papel} · {perfil.tenant.nome}
                    </span>
                </Button>
                <Popover
                    placement="top start"
                    className="w-64 rounded-couro border border-linha bg-superficie p-1 text-tinta shadow-xl"
                >
                    <Menu
                        className="outline-none"
                        onAction={(chave) => {
                            if (chave === 'conta') void navegar({ to: '/conta' })
                            else if (chave === 'tema') setTema(escolherTema(tema === 'escuro' ? 'claro' : 'escuro'))
                            else if (chave === 'sair') void sair()
                            else if (chave === 'instalar') void instalacao.instalar()
                            else if (chave === 'sugerir') setSugerindo(true)
                            else if (typeof chave === 'string' && chave.startsWith('couro:'))
                                setCouro(escolherCouro(chave.slice(6) as Couro))
                            else if (typeof chave === 'string' && chave.startsWith('empresa:'))
                                troca.mutate(chave.slice(8))
                        }}
                    >
                        {outras.length > 0 && (
                            <>
                                <MenuSection>
                                    <Header className={titulo}>Trocar de empresa</Header>
                                    {outras.map((t) => (
                                        <MenuItem key={t.id} id={`empresa:${t.id}`} textValue={t.nome} className={item}>
                                            <span>{t.nome}</span>
                                            <span className="text-xs text-suave group-data-[focused]:text-tinta/80">
                                                {t.papel}
                                            </span>
                                        </MenuItem>
                                    ))}
                                </MenuSection>
                                <Separator className={separador} />
                            </>
                        )}
                        <MenuItem id="conta" className={item}>
                            Minha conta
                        </MenuItem>
                        <MenuItem id="sugerir" className={item}>
                            Sugerir melhoria
                        </MenuItem>
                        <Separator className={separador} />
                        <MenuSection>
                            <Header className={titulo}>Aparência</Header>
                            <MenuItem id="tema" textValue="Tema escuro" className={item}>
                                <span>
                                    Tema escuro
                                    <span className="sr-only">{tema === 'escuro' ? ' (ligado)' : ' (desligado)'}</span>
                                </span>
                                <span
                                    aria-hidden
                                    data-ligado={tema === 'escuro' || undefined}
                                    className="relative h-4 w-7 shrink-0 rounded-full bg-linha transition-colors data-[ligado]:bg-acento"
                                >
                                    <span className="absolute top-0.5 left-0.5 h-3 w-3 rounded-full bg-superficie transition-transform in-data-[ligado]:translate-x-3" />
                                </span>
                            </MenuItem>
                        </MenuSection>
                        <MenuSection aria-label="Couro" className="flex items-center gap-1 px-3 py-1">
                            <Header className="flex-1 text-sm">Couro</Header>
                            {COUROS.map((c) => (
                                <MenuItem
                                    key={c.id}
                                    id={`couro:${c.id}`}
                                    textValue={`Couro ${c.nome}`}
                                    aria-label={`Couro ${c.nome}${c.id === couro ? ' (escolhido)' : ''}`}
                                    className="flex h-7 w-7 cursor-default items-center justify-center rounded-full outline-none data-[focused]:bg-trilho"
                                >
                                    <span
                                        title={c.nome}
                                        style={{ backgroundColor: c.amostra }}
                                        className={`flex h-5 w-5 items-center justify-center rounded-full text-[10px] text-white ${
                                            c.id === couro
                                                ? 'ring-2 ring-acento ring-offset-1 ring-offset-superficie'
                                                : ''
                                        }`}
                                    >
                                        {c.id === couro && <span aria-label="escolhido">✓</span>}
                                    </span>
                                </MenuItem>
                            ))}
                        </MenuSection>
                        <Separator className={separador} />
                        {instalacao.disponivel && (
                            <MenuItem id="instalar" className={item}>
                                Instalar o Acordu
                            </MenuItem>
                        )}
                        <MenuItem id="sair" className={item}>
                            Sair
                        </MenuItem>
                    </Menu>
                </Popover>
            </MenuTrigger>
            <JanelaSugestao aberta={sugerindo} aoMudar={setSugerindo} />
        </>
    )
}
