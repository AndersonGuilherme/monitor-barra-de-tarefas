# Monitor da Barra de Tarefas

![Ícone](monitor-icon.png)

Monitor para Windows x64 com CPU, RAM, GPU, VRAM, temperaturas e uso do Claude na barra de tarefas. Inclui configurações de exibição, acesso ao login oficial do Claude Code e leitura integrada de sensores pela LibreHardwareMonitorLib.

## Baixar e reinstalar depois de formatar

1. Abra este repositório público no GitHub. Não é necessário fazer login para baixar o programa.
2. Abra [a versão mais recente](https://github.com/AndersonGuilherme/monitor-barra-de-tarefas/releases/latest).
3. Em **Assets**, baixe `Monitor-Barra-de-Tarefas-v1.0.4-win-x64.zip`. O botão **Code > Download ZIP** baixa o código-fonte, não o aplicativo compilado.
4. Extraia o ZIP inteiro em uma pasta. Não execute o instalador dentro da visualização de ZIP do Windows.
5. Dê dois cliques em **Instalar.cmd**. Ele instala na sua pasta de aplicativos, cria atalhos na Área de Trabalho e no menu Iniciar e solicita uma autorização administrativa para iniciar com o Windows já lendo as temperaturas.
6. Abra o atalho **Monitor da Barra de Tarefas**. Se ele já estiver rodando, abrir novamente mostra as configurações.

O pacote já contém o executável e as bibliotecas necessárias. Não é preciso compilar. Requer **Windows 10/11 x64** e **.NET Framework 4.7.2 ou superior**. O aplicativo não tem assinatura digital de um fornecedor comercial.

Para usar sem instalar, execute `TaskbarMonitor.exe` na pasta extraída e mantenha a pasta `LibreHardwareMonitor`, o arquivo `.exe.config` e o ícone ao lado dele. Para atualizar uma instalação, escolha **Sair** no menu do monitor antes de executar o instalador da nova versão.

## Conectar o Claude novamente

O pacote não inclui conta, senha ou token. Depois de formatar:

1. Instale o **Claude Code para Windows** seguindo as [instruções oficiais](https://code.claude.com/docs/en/setup).
2. Nas configurações do monitor, abra **Conta Claude > Entrar / trocar conta**.
3. Termine a autorização no navegador e no terminal oficial que será aberto. O monitor detecta a atualização do login automaticamente.

São exibidos os limites da sessão de **5 horas** e da **semana**, quando fornecidos pela API da Anthropic. Não há contador diário nesta integração. A renovação automática pode ser desmarcada; quando ativa, ela faz uma solicitação mínima ao Claude, que pode consumir uso. Falhas temporárias mantêm os últimos números e seu horário de atualização.

O login é compartilhado com o Claude Code. Trocar a conta também altera a conta usada pela CLI. A API de uso pode mudar e não há garantia de disponibilidade permanente.

## Temperaturas da CPU, GPU, placa-mãe e discos

Não é preciso manter o LibreHardwareMonitor aberto: sua biblioteca está integrada ao programa.

Após formatar, instale o driver **PawnIO** se precisar dos sensores de CPU e placa-mãe. Obtenha-o somente no [site do projeto](https://pawnio.eu/) ou no [repositório oficial](https://github.com/namazso/PawnIO). O instalador deste monitor não instala drivers silenciosamente.

Em **Temperaturas**, o botão **Ativar temperaturas ao iniciar o Windows** solicita uma autorização administrativa uma única vez e cria uma tarefa agendada para a conta atual. A tarefa inicia o monitor com privilégios elevados ao entrar no Windows, após oito segundos, sem guardar sua senha nem pedir confirmação a cada login. As temperaturas de CPU e placa-mãe são ativadas na barra. A opção **Iniciar com o Windows (com temperaturas)** no menu permite desativar ou reativar essa tarefa. Use essa configuração novamente se mover o aplicativo de pasta. GPU/discos podem fornecer leituras sem esse acesso. Alguns sensores dependem do hardware e do driver; indisponibilidade aparece como `--`, nunca como uma temperatura inventada.

Se houver vários sensores de um grupo, a barra mostra a maior temperatura. A aba Temperaturas lista os sensores individualmente.

## Personalizar e abrir as configurações

Clique nos indicadores da barra, dê dois cliques no ícone perto do relógio ou use o atalho da Área de Trabalho. Na aba **Exibição**, marque os indicadores desejados, ajuste a posição e clique em **Salvar alterações**. Pelo menos um indicador deve ficar ativo.

O clique direito abre o menu, incluindo **Configurações**, **Iniciar com o Windows** e **Sair**. Fechar a janela de configurações mantém o monitor rodando.

## Dados locais

As preferências e o cache de uso ficam em `%LOCALAPPDATA%\TaskbarMonitor`. O login permanece no arquivo gerenciado pelo Claude Code em `%USERPROFILE%\.claude\.credentials.json`. Credenciais, preferências pessoais, capturas e diagnósticos não são publicados neste repositório nem incluídos na versão para download.

## Compilar e criar o pacote

No PowerShell do Windows, dentro da pasta do repositório:

```powershell
.\compilar.ps1 -Testar
.\empacotar.ps1 -Version 1.0.4
```

As dependências são baixadas da versão oficial **LibreHardwareMonitor v0.9.6**, com SHA256 fixo verificado antes da extração. O pacote final e seu checksum são gerados em `dist`. Não é preciso Visual Studio: o script usa o compilador do .NET Framework do Windows. GitHub Actions também compila, testa e guarda o pacote como artefato.

O instalador aceita `-SemInicializacao` e `-SemAbrir`. Para uma verificação isolada sem criar atalhos: `Instalar.ps1 -Destino <pasta-de-teste> -SemAbrir -SomenteArquivos`.

## Componentes e licenças

Veja [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) e `licenses`. A LibreHardwareMonitorLib é distribuída sem modificações sob MPL-2.0, com os avisos de terceiros do projeto original. Seu código-fonte correspondente está disponível na [tag v0.9.6](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/tree/v0.9.6). PawnIO é instalado separadamente. Não foi criado um novo driver de kernel.

O ícone do aplicativo é próprio e pode ser reproduzido por `criar-icone.ps1`.




## Atualizar pelo próprio programa

Use **Verificar atualizações** no menu perto do relógio, ou **Configurações > Atualizações**. A janela mostra a versão instalada, as novidades da versão estável mais recente e o botão **Baixar e instalar** quando existir uma versão mais nova.

O atualizador consulta exclusivamente este repositório público e baixa o ZIP pelo GitHub. Não precisa de Git instalado, conta ou token. O arquivo é verificado pelo SHA256 publicado e pelo digest do GitHub, quando disponível. Antes de substituir os arquivos, a versão anterior é copiada para backup. A atualização reinicia o monitor e preserva o login do Claude, as preferências e a tarefa de inicialização com temperaturas.

O Windows pode pedir autorização para substituir o programa em execução. Se o download ou a validação falhar, a instalação não é alterada; se a substituição falhar, o instalador tenta restaurar os arquivos do backup. Resultado e backups ficam em `%LOCALAPPDATA%\TaskbarMonitor`, nas pastas de atualização. A verificação é manual: o programa não instala versões sem sua confirmação.
