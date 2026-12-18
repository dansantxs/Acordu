import '@fontsource-variable/fraunces'
import '@fontsource-variable/source-sans-3'
import '../app/estilos.css'
import { lazy, StrictMode, Suspense } from 'react'
import { createRoot } from 'react-dom/client'

// Bancada dos componentes (design do F19, D1 e D7): entrada própria do Vite, construída só no modo `bancada` e nunca no
// build de produção. Sem script inline (a CSP de produção vale aqui): o tema começa no claro.
document.documentElement.dataset.tema = 'claro'

// Sob demanda, como nas telas: a tabela e os gráficos nunca entram no arquivo de entrada (ADR 0019, item 5).
const Bancada = lazy(() => import('./Bancada').then((m) => ({ default: m.Bancada })))

const raiz = document.getElementById('raiz')
if (!raiz) throw new Error('Elemento #raiz não encontrado.')

createRoot(raiz).render(
    <StrictMode>
        <Suspense>
            <Bancada />
        </Suspense>
    </StrictMode>,
)
