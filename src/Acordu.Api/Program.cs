using Acordu.Api.Composicao;
using Acordu.Api.Manutencao;

// Manutenção pela mesma imagem, no lugar da API (F22c): antes de montar qualquer coisa dela.
if (ComandoRefazerAnonimizacoes.Pedido(args))
    return await ComandoRefazerAnonimizacoes.ExecutarAsync(args);

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddAcorduApi(builder.Configuration);

var app = builder.Build();
_ = app.UseAcorduApi(); // endpoints de negócio são mapeados pela composição
app.Run();
return 0;

/// <summary>Exposto para os testes funcionais (WebApplicationFactory).</summary>
public partial class Program;
