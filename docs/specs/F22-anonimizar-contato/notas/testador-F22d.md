# F22d — notas do testador

- O caso de E2E depende da conta criada no primeiro teste de `fumaca.e2e.ts`: rode o arquivo inteiro, não com `-g` só nele. Nesta máquina o Chromium é o de `/opt/pw-browsers/chromium` (`launchOptions.executablePath` numa config fora do repositório).
- Sem teste nem conferência: leitor de tela de verdade e navegadores além do Chromium.
