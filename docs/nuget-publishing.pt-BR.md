# Publicando o TechDetect no NuGet

**Português (Brasil)** · [English](nuget-publishing.md)

Status (verificado no navegador em 2026-12-16):

- O `TechDetect` **1.0.0 foi enviado em 2026-12-16** pela página de upload do nuget.org (validação OK; **indexado e disponível para restore**, verificado via API flat-container em 2026-12-16). Página do pacote: https://www.nuget.org/packages/TechDetect
- O pacote irmão `WafSight` (mesma conta `rodrigoramosrs`) está publicado no nuget.org via CI com Trusted Publishing OIDC - esta configuração é o mesmo padrão dele.
- O pacote em si está pronto: metadados (licença MIT por expression, README, tags, repositório), `dotnet pack` verificado, pacote de símbolos gerado.

## O que já está configurado neste repo

- `.github/workflows/publish-nuget.yml` roda no push para a `main` (ou manualmente via `workflow_dispatch`): empacota `src/TechDetect/TechDetect.csproj`, troca um token OIDC de curta duração por uma API key temporária do NuGet (`NuGet/login@v1`, permissão `id-token: write`, usuário da variável `NUGET_USER` do repo = `rodrigoramosrs`), publica no nuget.org e no GitHub Packages (`--skip-duplicate`).
- Nenhuma API key de longa duração fica armazenada em lugar algum.
- Policy de Trusted Publishing criada no nuget.org em 2026-12-16 (dono `rodrigoramosrs`, repositório `techdetect`, workflow `publish-nuget.yml`, glob `*`, escopo de push de pacotes novos). Ela começa numa janela de ativação de 7 dias e fica permanente após a primeira publicação via CI bem-sucedida - use o botão "Activate for 7 days" na página Trusted Publishing se a janela expirar antes disso.

## Passos manuais restantes (lado da conta, uma única vez)

### 1. GitHub Billing & plans

Até o limite de gastos / meio de pagamento da conta ser resolvido, os jobs do GitHub Actions nem iniciam. A anotação de falha diz: "The job was not started because recent account payments have failed or your spending limit needs to be increased." Corrija em GitHub Settings -> Billing and plans e rode o workflow de novo.

### 2. Policy de Trusted Publishing no nuget.org

1. Abra https://www.nuget.org e faça login (Sign in with Microsoft).
2. Clique no seu nome de usuário (canto superior direito) e escolha **Trusted Publishing**.
3. Adicione uma nova policy com exatamente estes valores:
   - **Repository Owner:** `rodrigoramosrs`
   - **Repository:** `techdetect`
   - **Workflow File:** `publish-nuget.yml` (somente o nome do arquivo, sem o caminho `.github/workflows/`)
   - **Environment:** deixe vazio (o workflow não usa GitHub environments)
4. Dono da policy: você mesmo (`rodrigoramosrs`).

Observação para repo privado: a policy criada para um repositório privado do GitHub começa **temporariamente ativa por 7 dias**. Publique uma vez dentro dessa janela e ela fica permanentemente ativa; se a janela expirar, reinicie pelo mesmo painel.

### 3. Disparar a primeira publicação

Push para a `main`, ou rode manualmente:

```bash
gh workflow run publish-nuget.yml -R rodrigoramosrs/techdetect
```

### 4. Verificar

- Página do pacote: `https://www.nuget.org/packages/TechDetect`
- Instalar num projeto de teste: `dotnet add package TechDetect`

## Feed do GitHub Packages

O mesmo workflow também publica em `https://nuget.pkg.github.com/rodrigoramosrs/index.json`. Consumir desse feed exige um PAT do GitHub com `read:packages`:

```xml
<packageSources>
  <add key="github" value="https://nuget.pkg.github.com/rodrigoramosrs/index.json" />
</packageSources>
<packageSourceCredentials>
  <github>
    <add key="Username" value="rodrigoramosrs" />
    <add key="ClearTextPassword" value="%GITHUB_PAT%" />
  </github>
</packageSourceCredentials>
```

Defina a variável de ambiente `GITHUB_PAT` localmente; nunca commite o token.

## Novos releases

Aumente o `<Version>` em `src/TechDetect/TechDetect.csproj` e faça push para a `main`. O `--skip-duplicate` torna re-runs da mesma versão seguros (sem erro, sem sobrescrever). Depois que os dois feeds publicarem o pacote, o mesmo workflow cria a tag `v<Version>` e a GitHub Release com o `.nupkg` anexado. Tags, releases e assets existentes são reutilizados; se a tag já apuntar para outro commit, a execução para em vez de movê-la.

### Atualizações agendadas do catálogo

O `publish-nuget.yml` também roda semanalmente (`schedule: '0 6 * * 1'`, segundas às 06:00 UTC). Só em execuções agendadas/manuais, ele compara o catálogo público do `enthec/webappanalyzer` com `.github/upstream-state.json` (via `.github/scripts/update_technologies.py`): o merge acontece no máximo a cada 7 dias e só quando o conteúdo do catálogo muda de fato. As mesmas execuções também movem todo PackageReference NuGet para a versão estável mais recente. A publicação agendada só acontece quando algo muda de fato - os dados do catálogo, uma dependência da biblioteca publicada ou a versão do pacote resultante. Numa mudança real, ele mescla `technologies.json`/`categories.json`/`groups.json`, atualiza as dependências, roda build+test, sobe a versão patch, commita como `github-actions[bot]` e empacota/publica a nova versão na mesma execução, sob esta mesma policy de Trusted Publishing. Quando os secrets de repositório `CSC_LINK`/`CSC_KEY_PASSWORD` estão definidos, a `TechDetect.dll` publicada é assinada com Authenticode (osslsigncode) antes do empacotamento; sem eles, o pacote é gerado sem assinatura. Semanas sem mudança no upstream terminam logo após a etapa de checagem, sem empacotar nem publicar. Um disparo manual com `force_update` ignora a guarda de 7 dias.

Referência: https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing
