# Guida ai pattern del template

Il docente ci ha chiesto di riportare il progetto il più possibile sul **template del corso** ([onitsmart/Unibo-Template](https://github.com/onitsmart/Unibo-Template), commit `c626ada`) e sul modo di sviluppare visto nei laboratori, anche rinunciando a sicurezza e ad altre comodità. Questa guida è il riferimento per ogni PR di allineamento: per ogni pattern dice **che cosa fa, com'è nel template, com'è da noi oggi, come deve diventare** e quali **difetti del template non vanno copiati**.

Com'è fatto il template in generale e come l'abbiamo adattato: [template-e-adattamento.md](./template-e-adattamento.md). Se i due documenti si contraddicono su un punto che una PR di allineamento ha cambiato, vale questa guida e la PR aggiorna anche l'altro.

## Come si usa

- Ogni sezione ha lo stesso schema: **Che cosa fa** · **Template** (estratto breve con il file) · **Da noi** (oggi → dopo) · **Non copiare**.
- I riferimenti `file:riga` del template valgono per il commit `c626ada`. Gli estratti sono corti apposta: per il resto aprite il file del template sul vostro computer.
- Gli esempi «dopo» sono la forma da raggiungere. Controllate sempre nomi e firme sul codice reale prima di scrivere: se un esempio non compila, vale il codice del repo e si corregge la guida.
- **Prima di una PR: rifate i conteggi** (quanti `record`, quanti `new XService(`, ecc.). I numeri in questa guida sono del 17/12/2026 e cambiano a ogni PR.
- Scegliete **un pattern per volta**: una PR di allineamento cambia una cosa sola, con la lista chiusa dei file indicata nell'issue.

## I difetti del template da non importare

Il template è un punto di partenza didattico e ha difetti, ma **non sono tutti uguali**: alcuni si rompono davvero (D-02, D-06, D-10, D-17, D-19, D-25), uno è meno grave di come sembrava dal codice (D-05, D-24), altri non si manifestano (D-03, D-07, D-16, D-21). Il 17/12/2026 li abbiamo provati uno per uno facendo girare il template (Production, Kestrel locale, `curl` e un client SignalR di Node): la colonna «Provato» dice cosa è successo, «Decisione» se vanno corretti o possono restare. Si copia la **forma**, non gli errori. Ogni sezione richiama i suoi; qui l'elenco completo, con la sigla usata nelle issue.

| Sigla | Dove | Problema | Provato sul template il 17/12 | Decisione |
|---|---|---|---|---|
| D-01 | `UsersController.cs:80-83` | `catch (Exception e)` mostra `e.Message` e nasconde qualunque bug come errore di validazione | non provato (serve un'eccezione dal servizio) | Correggere — catturare solo `OperazioneNonConsentitaException` |
| D-02 | `UsersController.cs:94-102` | `Delete` non cancella, ma dice «Utente cancellato» | **provato:** mostra «Utente cancellato», gli utenti restano 4 e la pagina di modifica risponde ancora 200 | Correggere — ogni azione fa quello che dice, con un `Handle` e un test |
| D-03 | `PagingViewModel.cs`, `IndexViewModel.cs:47` | `GetRoute()` usa `.GetAwaiter().GetResult()` (blocca, rischio deadlock) | **provato:** i link di pagina funzionano, nessun blocco | Lasciare, ma meglio asincrono — `GetRoute()` asincrono |
| D-04 | `_TemplateDbContext.cs:15` | il seed gira nel costruttore del `DbContext`, a ogni richiesta | non osservabile da fuori (letto nel codice) | Correggere (già fatto da noi) — seed una volta sola all'avvio |
| D-05 | `Edit.cshtml:50-81` | nel form di modifica manca `<input asp-for="Id" hidden>` (c'è solo in quello di Delete): l'`Id` arriva soltanto dall'URL dell'`action` | **provato: NON è un bug nel flusso normale.** L'`action` del form contiene già l'id (`/Example/Users/Edit/<guid>`, per il valore di rotta ambiente di `Url.Action`) e il model binding lo prende dalla rotta: il salvataggio ha aggiornato l'utente senza duplicarlo. Fragile: se l'URL non ha l'id si crea un duplicato (provato) | Aggiungere l'`Id` nascosto (costo zero) — `Id` nascosto sempre presente |
| D-06 | `User.Commands.cs:25-30` | `Email` mai aggiornata in modifica; `Id` inesistente crea un record nuovo | **provato:** inviata `nuova@test.it`, l'email resta quella vecchia | Correggere — in modifica si aggiornano tutti i campi; `Id` inesistente = errore |
| D-07 | `AuthenticatedBaseController.cs:42-43`, `LoginController.cs:40, :98` | `SignInAsync`/`SignOutAsync` senza `await` | **provato: non si manifesta.** Il logout cancella il cookie e rimanda al login | Lasciare, ma con `await` — sempre `await` |
| D-08 | `AuthenticatedBaseController.cs:31, :51-54` | `try { } catch (Exception) { throw; }` inutile; `.First()` sul claim lancia se manca | non raggiungibile (serve un cookie senza claim Email) | Lasciare — nessun `try` vuoto, claim letto con controllo |
| D-09 | `LoginController.cs:47, :58` | `Redirect(returnUrl)` senza `Url.IsLocalUrl`: open redirect | **provato:** dopo un login corretto `Location: https://example.com/phishing` | Correggere (una riga) — sempre `Url.IsLocalUrl` (già così da noi) |
| D-10 | `Login.cshtml` | niente mostra l'errore `LoginError` messo nel `ModelState` | **provato:** con password sbagliata si torna al form senza nessun messaggio | Correggere — messaggio visibile |
| D-11 | `Alerts.cs:177` | il testo dell'alert entra in una stringa JS tra apici senza escape: un apice rompe lo script | **simulato:** il testo `L'utente…` dà `SyntaxError` nello script del toast. Nell'app l'unico messaggio con apice è quello della base su claim mancante, quindi non l'ho fatto comparire | Correggere (escape) — escape del testo nei toast |
| D-12 | `Paging.cs:37-39` | `ApplyPaging` non pagina se `OrderBy` è vuoto | **provato:** con `OrderBy` vuoto e `PageSize=1` tornano tutte le 3 righe. Inoltre `OrderBy=Inesistente` dà **500** (il nome va a System.Linq.Dynamic.Core senza controllo) | Correggere — ordinamento di default sempre presente |
| D-13 | `User.Queries.cs:84, :112` | `Contains(…, StringComparison.OrdinalIgnoreCase)` non verificato con un database SQL | **provato:** `Filter=EMAIL2` trova `email2@test.it` con InMemory | Lasciare (rivedere se cambia provider) — va bene con InMemory; da rivedere se cambia provider |
| D-14 | `User.cs:31` | SHA-256 senza sale | non provato (nota del template: solo demo) | Lasciare — solo per la demo, dichiarato |
| D-15 | `_PagingPartial.cshtml:36` | chiama `onit.navigateUrlWithoutHystory`, che non esiste (esiste `utilities.…`) | `onit` non è definito in nessun file JS (cercato con grep). Non cliccato nel browser | Correggere — `utilities.navigateUrlWithoutHystory` |
| D-16 | `site.ts:20, :38` | `postJsonT/getJsonT` usano `this.postJson` dentro una funzione di namespace: `this` non è il namespace | **provato:** `utilities.postJsonT(...)` funziona; fallisce (`this.postJson is not a function`) solo se la funzione è staccata (`const f = utilities.postJsonT; f()`) | Lasciare, ma meglio chiamare per nome — chiamare `utilities.postJson` per nome |
| D-17 | `Edit.cshtml:110`, `TemplateHub.cs:21` | per un record nuovo `Id` è vuoto e `JoinGroup` parte senza argomento | **provato:** `JoinGroup()` senza argomento o con `""` dà errore dal server; la pagina «nuovo utente» scrive `new SignalRConnectionManager("/templateHub", "", ...)` e il `catch` riprova ogni 5 secondi senza fine (letto nel codice) | Correggere — `JoinGroup` solo con un `Guid` valido |
| D-18 | `Startup.cs:87` | `UseExceptionHandler("/Home/Error")` ma nessuna action `Error` | **provato:** `/Home/Error` dà 404; un'eccezione vera (`OrderBy=Inesistente`) in Production risponde 500 con corpo **vuoto** | Correggere — la pagina di errore esiste |
| D-19 | `HomeController.cs:23` | `Referer.ToString()` lancia se manca l'header | **provato:** `POST /Home/ChangeLanguageTo` senza `Referer` → 500, con `Referer` → 302 | Correggere — controllo del valore nullo |
| D-20 | `SignalRPublishDomainEvents.cs:25-32` | `catch RuntimeBinderException` ignora in silenzio un evento senza `When` | non provato (servirebbe un evento senza `When`) | Correggere (log) — log dell'evento non gestito |
| D-21 | `UsersController.cs:25` | l'unbinder si registra nel costruttore a ogni richiesta | **provato: non si manifesta.** 3 richieste di fila rispondono 200 | Lasciare — registrazione una volta sola |
| D-22 | `IndexViewModel.cs:32-45` | `ToUsersIndexQuery()` non imposta `IdCurrentUser` | **provato:** l'utente connesso (`email1`) compare nell'elenco | Correggere — il ViewModel riceve l'utente corrente |
| D-23 | `_LayoutHtml.cshtml:6` | titolo fisso `- OnModuli`, residuo di un altro prodotto | **provato:** `<title>Login - OnModuli</title>` | Correggere (banale) — titolo `PortPlanner` |
| D-24 | `Startup.cs:100-108` | il file provider espone `node_modules` e `Areas` come file statici | **provato, più lieve del previsto:** `.cs`, `.cshtml`, `.scss` e `appsettings.json` danno 404 (tipo di file sconosciuto per `UseStaticFiles`). Si servono invece `.ts`, `.d.ts`, `.js`, `.js.map` e **tutto** `node_modules`, anche senza login | Lasciare, o limitare le estensioni — espone solo le estensioni di front-end (`.js`, `.css`, `.map`) |
| D-25 | `EditViewModel.cs:15-23` | nessun `[Required]`/`[EmailAddress]`/`[MaxLength]` sul ViewModel di modifica | **provato:** email vuota e `nonemail` creano ugualmente un utente (da 4 a 5 e 6) | Correggere — validazione sul ViewModel |

---

## 1. Servizio `partial` con solo il `DbContext`

**Che cosa fa.** Un servizio per area funzionale (`TeamService`, `AnagraficaService`…) raccoglie le operazioni in due file: `X.Queries.cs` per le letture, `X.Commands.cs` per le scritture. Dipende **solo** dal `DbContext`: non riceve altri servizi.

**Template** (`Services/Shared/_SharedService.cs:3-11`):
```csharp
public partial class SharedService
{
    TemplateDbContext _dbContext;
    public SharedService(TemplateDbContext dbContext) { _dbContext = dbContext; }
}
```
Il prefisso `_` nel nome del file tiene `_SharedService.cs` in cima alla cartella. Registrazione: `container.AddScoped<SharedService>();` in `Container.cs`.

**Da noi.**
- Ogni servizio riceve solo il `DbContext`: niente altri servizi, parametri opzionali o `new` nascosti.
  ```csharp
  public partial class TeamService
  {
      private readonly PortPlannerDbContext _dbContext;
      public TeamService(PortPlannerDbContext dbContext) { _dbContext = dbContext; }
  }
  ```
- **Lettura che serve a più servizi** (assenze del giorno, riepilogo ore, valutazione di un turno): `internal static` accanto all'entità (`Assenza.DelGiorno`) o, se non ce n'è una chiara, nel servizio che la possiede (`ValidazioneService.ValutaTurno`, `TurniService.RiepilogoOre`). Riceve il `DbContext` del chiamante, così la regola sta in un posto solo. La query pubblica esiste solo se l'app la usa, e richiama la statica.
  ```csharp
  public Task<RiepilogoOreDTO> Query(RiepilogoOreQuery qry) => RiepilogoOre(_dbContext, qry);
  internal static async Task<RiepilogoOreDTO> RiepilogoOre(PortPlannerDbContext db, RiepilogoOreQuery qry) { ... }
  ```
- **Il gate (`TeamMutationGate`) lo acquisisce il chiamante, mai la funzione statica**: il semaforo non è rientrante. `Richiesta.Crea` controlla e aggiunge; gate e `SaveChanges` stanno in `RichiesteService` e in `PianificazioneService`.
- **Logica condivisa tra servizi** (per esempio scollegare le richieste da un'assegnazione): una **funzione statica accanto all'entità**, come `User.IsMatchWithPassword` nel template. Riceve il `DbContext` del chiamante e non fa `SaveChanges`: lo fa il servizio, una volta.
  ```csharp
  // Services/Richieste/Richiesta.cs
  internal static async Task ScollegaDaAssegnazioni(PortPlannerDbContext db, IEnumerable<AssegnazionePersona> assegnazioni) { ... }
  // nel servizio
  await Richiesta.ScollegaDaAssegnazioni(_dbContext, assegnazioni);
  await _dbContext.SaveChangesAsync();
  ```
  Le operazioni per slot mantengono eccezionalmente i salvataggi condizionali già esistenti, per non cambiare il comportamento dei chiamanti. `ArchiviaTeam` resta invece statico in `TeamService` e usa il gate condiviso senza riceverlo come parametro.

**Non copiare.** Niente: la forma è semplice e corretta. Attenzione solo a non portare dentro un altro servizio «per comodità».

---

## 2. `Query(qry)` e `Handle(cmd)` con oggetti richiesta e DTO

**Che cosa fa.** Ogni operazione è una classe richiesta e, per le letture, una classe DTO. Il metodo si chiama sempre `Query` (letture) o `Handle` (scritture): è il **tipo del parametro** a scegliere l'operazione (overload). Il DTO restituito non è mai l'entità.

**Template** (`User.Queries.cs:10-68, :77, :105`):
```csharp
public class UsersIndexQuery { public Guid IdCurrentUser {get;set;} public string Filter {get;set;} public Paging Paging {get;set;} }
public class UsersIndexDTO { public IEnumerable<User> Users {get;set;} public int Count {get;set;}
    public class User { public Guid Id {get;set;} public string Email {get;set;} }
}
public async Task<UsersIndexDTO> Query(UsersIndexQuery qry) { ... }   // lettura
public async Task<Guid> Handle(AddOrUpdateUserCommand cmd) { ... }    // scrittura
```
Il DTO annida le righe (`UsersIndexDTO.User`) ed espone `Count`. Il DTO si costruisce con `.Select(x => new UsersIndexDTO.User { ... })`. Le richieste e i DTO stanno nello stesso file del servizio, sopra la classe.

**Da noi.**
- **Classi con `get; set;`, non `record`.** Il template non usa mai i `record`.
  ```csharp
  // prima
  public sealed record CambiaContrattoCommand(Guid DipendenteId, TipoContratto Tipo, ...);
  var cmd = new CambiaContrattoCommand(id, tipo, ...);
  var altro = cmd with { Confermato = true };

  // dopo
  public class CambiaContrattoCommand { public Guid DipendenteId {get;set;} public TipoContratto Tipo {get;set;} }
  var cmd = new CambiaContrattoCommand { DipendenteId = id, Tipo = tipo };
  ```
  Con un `record`, due comandi uguali per valore sono uguali (`==`). Con una classe no: prima di convertire cercate `with {`, `==` tra DTO e `Assert.Equal` su oggetti interi nei test. Eccezione: `ChiaveSlot` resta `struct` (è chiave di dizionario).
- Un'operazione = una richiesta + un `Query`/`Handle`. Niente metodi con nomi diversi per la stessa famiglia (`GetTeam`, `LoadTeam`…).
- **DTO di riga in classi separate, non annidate.** Il template li annida (`UsersIndexDTO.User`); noi scriviamo una classe per riga accanto al DTO che la contiene (`ElencoDipendentiDTO.Dipendenti` è una `List<DipendenteElencoDTO>`). È una scelta voluta: il codice esistente non si cambia.

**Non copiare.** D-06: `Handle` che aggiorna solo alcuni campi o crea un record nuovo se l'`Id` non esiste. In modifica si aggiornano tutti i campi e un `Id` sconosciuto è un errore.

---

## 3. Filtro, conteggio e paginazione nella query

**Che cosa fa.** Una query elenco costruisce la `IQueryable`, applica il filtro, **calcola `Count` prima del paging**, poi applica ordinamento e pagina.

**Template** (`User.Queries.cs:107-128`):
```csharp
var queryable = _dbContext.Users.Where(x => x.Id != qry.IdCurrentUser);
if (string.IsNullOrWhiteSpace(qry.Filter) == false)
    queryable = queryable.Where(x => x.Email.Contains(qry.Filter, StringComparison.OrdinalIgnoreCase));
return new UsersIndexDTO {
    Users = await queryable.ApplyPaging(qry.Paging).Select(...).ToArrayAsync(),
    Count = await queryable.CountAsync() };
```
`Paging` (`{Page=1, PageSize=128, OrderBy, OrderByDescending, OneMoreItem}`) e le estensioni `ApplyPaging`/`ApplyOrder` stanno in `Infrastructure/Paging.cs` e usano `System.Linq.Dynamic.Core` per ordinare con il nome di una proprietà come stringa.

**Da noi.** `ElencoDipendentiQuery` ha un `Paging` e usa `ApplyPaging` e `Count`; l'unica differenza è che la sorgente è una lista in memoria (`AsQueryable()`, quindi niente `ToListAsync`/`CountAsync`), pre-ordinata per cognome e nome come secondo criterio. `ApplyPaging` pagina anche senza `OrderBy` (D-12 corretto). Il default è 25 per pagina.

**Non copiare.** D-12: nel template, se `OrderBy` è vuoto `ApplyPaging` non pagina. Mettete sempre un ordinamento di default nel costruttore del ViewModel. D-13: `Contains(…, StringComparison)` va con InMemory; se cambia il provider si rivede.

---

## 4. Eccezione di dominio tipizzata

**Che cosa fa.** I servizi segnalano con un'eccezione tipizzata le operazioni rifiutate dalle regole applicative. I controller le traducono in messaggi e risposte HTTP appropriate.

**Template** (`LoginException.cs:5-8`, `LoginController.cs:86`):
```csharp
catch (LoginException e) { ModelState.AddModelError(LoginErrorModelStateKey, e.Message); }
```

**Da noi.**
- `PortPlanner.Infrastructure.OperazioneNonConsentitaException` è il tipo comune per i rifiuti applicativi, compresi i conflitti dell'Undo del team. Sostituisce `ConflittoUndoTeamException`. Le ricerche di dati che possono essere assenti usano `SingleOrDefaultAsync` e segnalano esplicitamente l'assenza, rispettando i filtri di accesso.
- Il servizio rifiuta l'operazione anche in presenza di più disponibilità per lo stesso dipendente e giorno, di un comando di modifica dell'appartenenza senza istante o di un team attivo senza il proprio capogruppo tra i membri. Questi tre controlli usano `OperazioneNonConsentitaException` e conservano i messaggi esistenti.
- `LoginException` gestisce il login. `ScritturaUndoTeamException` descrive l'esito di un errore di salvataggio durante l'Undo. Le eccezioni tecniche del framework e quelle sugli argomenti seguono la gestione degli errori tecnici.
- Il ViewModel del lavoratore usa DataAnnotations per la validazione dei campi. Il Core conserva tutte le validazioni applicative e segnala il primo errore con l'eccezione di dominio. Il DTO di salvataggio ha eliminato il dizionario `Errori`. Il controller mostra il messaggio del servizio nel riepilogo del modulo.
- Le **regole contrattuali producono avvisi** nel risultato. L'eccezione segnala le regole che bloccano l'operazione, come la stessa persona su due siti nello stesso slot.

**Non copiare.** D-01: un `catch (Exception)` generico può presentare un errore tecnico come un rifiuto applicativo. Un errore tecnico inatteso deve emergere nei log.

---

## 5. Entità e `DbContext`

**Che cosa fa.** Ogni entità ha un file nella cartella del gruppo a cui appartiene. Il `DbContext` espone un `DbSet` per entità e usa le convenzioni di EF e le annotazioni.

**Template** (`Services/Shared/User.cs:9-36`, `_TemplateDbContext.cs:7-19`):
```csharp
public class User {
    [Key] [DatabaseGenerated(DatabaseGeneratedOption.Identity)] public Guid Id { get; set; }
    public string Email { get; set; } ...
    public bool IsMatchWithPassword(string password) { ... }
}
public class TemplateDbContext : DbContext {
    public DbSet<User> Users { get; set; }   // nessun OnModelCreating
}
```
`Guid Id` con `[Key]` e `[DatabaseGenerated]`, solo proprietà, l'unica logica è un metodo sull'entità. Nessuna relazione scritta, nessun indice, nessun `[Required]`/`[MaxLength]`.

**Prima della #228.** I 17 `DbSet` erano distribuiti in sette file per funzione. `OnModelCreating` caricava 15 configurazioni Fluent da sette file, con 11 relazioni `Restrict`, 11 `Cascade` e quattro `SetNull`.

**Con la #228 e la #229.** Tutti i 17 `DbSet` sono in `Services/_PortPlannerDbContext.cs`, senza `OnModelCreating`. Le 26 relazioni mantengono le stesse FK e la stessa obbligatorietà. `[InverseProperty(nameof(Team.Membri))]` collega `Dipendente.Team` ai membri, mentre `[ForeignKey(nameof(CapogruppoId))]` identifica la FK di `Team.Capogruppo`. Il contesto non è più `partial`: gli helper per le richieste sono in `Richiesta.cs`.

- EF usa `Cascade` per le 16 FK obbligatorie e `ClientSetNull` per le 10 opzionali. Gli otto test della #223 passano con entrambi i modelli. Verificano, tra l'altro, l'archiviazione selettiva degli slot, lo scollegamento esplicito, la conservazione dello storico e le protezioni dell'Undo.
- I servizi continuano a controllare i duplicati nei giorni di disponibilità e nelle preferenze, a cercare il turno per barca, data e slot prima della scrittura serializzata e a validare i testi di avvisi e notifiche. I tre indici univoci espliciti e i vincoli Fluent sui testi sono rimossi. InMemory applicava l'obbligatorietà del titolo, mentre le lunghezze massime e gli indici univoci non venivano fatti rispettare dal provider.
- `Richiesta.AssegnazionePersona` passa da uno-a-uno a molti-a-uno e perde l'indice univoco convenzionale. Il servizio garantisce che una stessa assegnazione sia collegata al massimo a una richiesta. L'accettazione associa una nuova assegnazione. Il ripristino controlla sia i collegamenti salvati sia quelli ancora nel contesto.

**Non copiare.** D-04: il seed nel costruttore del `DbContext`. Il seed (`DataGenerator`) gira una volta all'avvio, non a ogni richiesta. Ogni entità nuova va aggiunta al seed, altrimenti la demo parte vuota.

---

## 6. Controller sottile e ViewModel che si mappa

**Che cosa fa.** Il controller non usa mai il `DbContext`. Ogni azione ha sempre la stessa forma: dal ViewModel si costruisce la richiesta, si chiama il servizio, il ViewModel si riempie col risultato, si restituisce la vista. Il ViewModel è l'**unico** posto che traduce tra DTO del servizio e interfaccia.

**Template** (`UsersController.cs:12-35`, `EditViewModel.cs:25-52`, `IndexViewModel.cs:26-45`):
```csharp
[HttpGet]
public virtual async Task<IActionResult> Index(IndexViewModel model)
{
    var users = await _sharedService.Query(model.ToUsersIndexQuery());
    model.SetUsers(users);
    return View(model);
}
```
```csharp
public void SetUser(UserDetailDTO dto) { if (dto != null) { Id = dto.Id; Email = dto.Email; } }
public AddOrUpdateUserCommand ToAddOrUpdateUserCommand() => new AddOrUpdateUserCommand { Id = Id, Email = Email, ... };
public string ToJson() { return Infrastructure.JsonSerializer.ToJsonCamelCase(this); }
```
Le etichette sono `[Display(Name = "Nome")]` sulle proprietà. Le righe di un elenco sono classi dedicate costruite dal DTO (`UserIndexViewModel(UsersIndexDTO.User)`). Il ViewModel con il generatore `.d.ts` porta `[TypeScriptModule("Area.Cartella.Server")]`.

**Da noi.**
- Oggi il controller costruisce il comando a mano e molti form espongono i comandi del Core direttamente in `[FromBody]` (rischio di over-posting: il browser potrebbe riempire campi che non doveva).
  ```csharp
  var comando = new CreaTeamCommand { Nome = nome, CapogruppoId = capogruppoId.Value };
  ```
- Dopo:
  ```csharp
  public class TeamEditViewModel
  {
      public Guid? Id { get; set; }
      public string Nome { get; set; }
      public Guid? CapogruppoId { get; set; }
      public CreaTeamCommand ToCreaTeamCommand() => new() { Nome = Nome, CapogruppoId = CapogruppoId ?? Guid.Empty };
  }
  var team = await _teamService.Handle(model.ToCreaTeamCommand());
  ```
- Regola: i **comandi del Core non si usano come modello del form**. Il form ha il suo ViewModel.

**Non copiare.** D-22: `ToXxxQuery()` deve ricevere dal controller i dati che non stanno nel form (utente corrente, ecc.); non lasciare `Guid.Empty`. D-25: il ViewModel di modifica ha `[Required]`/`[MaxLength]`.

---

## 7. `Edit(Guid? id)` unico e Post-Redirect-Get con `Alerts`

**Che cosa fa.** Una sola azione `Edit` serve per creare e per modificare: `id` assente vuol dire «nuovo». `New()` rimanda a `Edit()`. Il POST **non restituisce mai una vista**: valida, esegue, mette un messaggio e fa **redirect** (Post-Redirect-Get). Così il refresh non rimanda il form e gli errori sopravvivono al redirect.

**Template** (`UsersController.cs:37-102`):
```csharp
[HttpGet] public virtual IActionResult New() { return RedirectToAction(Actions.Edit()); }
[HttpGet] public virtual async Task<IActionResult> Edit(Guid? id)
{
    var model = new EditViewModel();
    if (id.HasValue) model.SetUser(await _sharedService.Query(new UserDetailQuery { Id = id.Value }));
    return View(model);
}
// POST: se ModelState.IsValid -> Handle -> Alerts.AddSuccess(this, "...");
//       eccezione -> ModelState.AddModelError(string.Empty, e.Message);
//       non valido -> Alerts.AddError(this, "Errore in aggiornamento");
//       SEMPRE RedirectToAction(Actions.Edit(model.Id))
```
La vista distingue i due casi con `Model.Id != null`: titolo diverso, menu «Altre azioni» solo in modifica. `Id` è `Guid?` anche nel command e `Handle` fa upsert.

**Come passano i messaggi attraverso il redirect.** Due filtri sul controller base (`[Alerts]`, `[ModelStateToTempData]`):
- `[Alerts]` (`Alerts.cs:113-153`): dopo un redirect serializza i messaggi in `TempData` e li rilegge nella richiesta successiva. API: `Alerts.AddInfo/AddSuccess/AddWarning/AddError(this, testo[, millisecondi])`.
- `[ModelStateToTempData]` (`ModelStateToTempData.cs:13-51`): su redirect con `ModelState` non valido salva valori tentati ed errori, e li rimette nel `ModelState` sulla vista.
- Il layout mostra i messaggi come toast (`@this.RenderAlertsWithToastify()`).

**Da noi.**
- Oggi: `Nuovo`/`Modifica`/`Salva` in Utenti; `Edit`/`Elimina` da modali in Team; il `Salva` su errore ritorna una vista (niente PRG); 31 azioni sono POST JSON `[FromBody]` con un helper `Esegui<T>` che il JS poi trasforma in toast.
- Dopo:
  ```csharp
  [HttpGet] public virtual IActionResult New() => RedirectToAction(Actions.Edit());
  [HttpGet] public virtual async Task<IActionResult> Edit(Guid? id) { /* SetXxx solo se id.HasValue */ return View(model); }
  [HttpPost] public virtual async Task<IActionResult> Edit(TeamEditViewModel model)
  {
      if (!ModelState.IsValid) { Alerts.AddError(this, "Controlla i dati"); return RedirectToAction(Actions.Edit(model.Id)); }
      try
      {
          var risultato = await _teamService.Handle(model.ToCreaTeamCommand());
          Alerts.AddSuccess(this, "Team creato");
          return RedirectToAction(Actions.Edit(risultato.TeamId));
      }
      catch (OperazioneNonConsentitaException e) { ModelState.AddModelError(string.Empty, e.Message); }
      return RedirectToAction(Actions.Edit(model.Id));
  }
  ```
- Nel form: `<input asp-for="Id" type="hidden" />` sempre presente.
- Team tiene le modali: un solo POST `Edit` crea e modifica, senza pagina né `Edit` GET.
- **Il toast «Annulla» resta un requisito del progetto** anche se il template non lo ha. Si fa con un form «Annulla» nel toast che porta un **token** dello `UndoStore` (monouso, legato all'utente, con scadenza). Il token non è un token anti-CSRF.

**Non copiare.** D-01 (`catch (Exception)`), D-02 (`Delete` che non cancella), D-05 (l'`Id` arriva solo dall'URL: aggiungere comunque l'`Id` nascosto), D-11 (apici nei messaggi dei toast: serve l'escape), D-10 (l'errore del login deve vedersi).

---

## 8. Rotte tipizzate con SG4MVC

**Che cosa fa.** Le URL non si scrivono come stringhe: le genera SG4MVC (un generatore di codice) a partire dai controller. Rinominare un'azione fa **non compilare** i punti che la usano, invece di rompersi a runtime con un 404.

**Template** (`UsersController.cs:40, :91, :101`; `Index.cshtml:13, :44`):
```csharp
return RedirectToAction(Actions.Edit());              // nel controller, azione dello stesso controller
return RedirectToAction(Actions.Edit(model.Id));      // con parametri
```
```cshtml
<a href="@Url.Action(MVC.Example.Users.Edit(user.Id))">Modifica</a>   @* nelle view e fuori dal controller *@
```
Con un'area: `MVC.<Area>.<Controller>.<Azione>()`. Senza area: `MVC.<Controller>.<Azione>()`. Requisiti, **già soddisfatti da noi**: pacchetto `SG4MVC`, `[assembly: Sg4Mvc.GenerateSg4Mvc]`, controller `partial`, azioni `public virtual`. Come funziona: ogni controller `partial` riceve a build una seconda metà generata. `MVC.Dashboard.Index()` **non esegue** l'azione: restituisce un oggetto che descrive controller, azione e parametri, e `RedirectToAction` o `Url.Action` lo trasformano in rotta.

**Da noi.** Fatto (#203, PR #204-#214): tutti i `RedirectToAction` dei controller usano `Actions.X()` e quasi tutte le view usano `Url.Action(MVC...)`; nessun `RedirectToAction(nameof(...))` rimasto. Il JS non scrive gli URL: li legge da `data-url-*` messi dalla vista.
```csharp
return RedirectToAction(Actions.Index(team.Id));
```
```cshtml
<a href="@Url.Action(MVC.Capogruppo.Avvisi.Index())">Avvisi</a>
<div id="griglia" data-url-segna="@Url.Action(MVC.Supervisore.DettaglioGiorno.Segna())"></div>
```
```typescript
const radice = document.getElementById("griglia")!;
await utilities.postJson(radice.dataset.urlSegna!, dati);
```
**Verificato:** `RedirectToAction(Actions.X())` ritorna un `RedirectToRouteResult`, non un `RedirectToActionResult`; i due test `TeamWebTests` e `UtenteIdControllerTests` controllano questo tipo.

**Scostamenti noti** (voluti o temporanei):
- `IndirizzoScheda` in `_RichiesteRicevute` con 6 `AddRouteValue`: sono schede, non paginazione.
- Ternario tipizzato `cap ? MVC.Capogruppo... : MVC.Supervisore...` nelle partial condivise tra aree: si tiene, il template non ha aree condivise.
- `VociMenu` usa un'azione tipizzata e `GetAwaiter().GetResult()`, come `IndexViewModel` del template.
- `ViewData["IndirizzoAnnullaAvvisoServer"]`: sparisce con la PR 22.
- `fetch` inline in `_Layout` e `_LayoutDipendente` (PR 23) e `/hub/portplanner` (PR 18).
- Link testuali nel Core e nel DB, `DestinazioneNotifica` e `LeggiBarcaId`: il Core non conosce MVC e i link già salvati restano validi.

**Non copiare.** Niente di specifico, ma attenzione a D-03 se si usa `GetRoute()` (sezione 11).

---

## 9. `AuthenticatedBaseController` e identità

**Che cosa fa.** La base di tutti i controller autenticati: `[Authorize]`, `[Alerts]`, `[ModelStateToTempData]`, `[ResponseCache(NoStore)]`. Mette in `ViewData` un'**identità** (`IdentitaViewModel`: email e avatar) che il layout mostra.

**Template** (`Areas/AuthenticatedBaseController.cs:13-55`):
```csharp
[Authorize] [Alerts] [ModelStateToTempData] [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public partial class AuthenticatedBaseController : Controller
{
    protected IdentitaViewModel Identita => (IdentitaViewModel)ViewData[IdentitaViewModel.VIEWDATA_IDENTITACORRENTE_KEY];
    public override void OnActionExecuting(ActionExecutingContext context)
    {   /* legge solo il claim Email e lo mette in ViewData */ }
}
```
Il claim `NameIdentifier` (l'Id utente) viene scritto al login ma **nessun codice del template lo legge**.

**Da noi.**
- Oggi la base fa query a ogni azione e, per Supervisore e Capogruppo, anche una **scrittura** (`PreparaRichieste`: passa le richieste scadute a `Scaduta` e crea avvisi). In più `Startup.AggiornaAccesso` rivalida il cookie con 3 query a ogni richiesta.
- Dopo: la base legge solo l'email; `DipendenteId` e `TeamId` si leggono dal database nel controller che ne ha bisogno; i badge (richieste, avvisi, notifiche) arrivano da un GET `Conteggio` e si aggiornano via SignalR; `AggiornaAccesso` sparisce.
- `UtenteId` (l'Id dal claim `NameIdentifier`) **resta**: il template lo scrive al login, ed è già un solo metodo nella base.
- **La scadenza delle richieste non si scrive più.** All'inizio dello slot una richiesta ancora `InAttesa` si mostra come «Rifiutata (scaduta)», calcolata in lettura; nel database resta `InAttesa`.
  ```csharp
  public bool ScadutaPerTempo => Stato == StatoRichiesta.InAttesa && Oggi >= InizioSlot;
  public StatoRichiesta StatoEffettivo => ScadutaPerTempo ? StatoRichiesta.Rifiutata : Stato;
  ```
  Filtri e badge usano `StatoEffettivo`; `Handle(Accetta)` rifiuta una richiesta scaduta. Spariscono la scheda «Scadute» e l'avviso al capogruppo. **È una regola di dominio che cambia:** la PR che lo fa aggiorna `docs/02-progettazione/specifiche-dettagliate.md` nella stessa PR.

**Ruoli per area (scelta voluta).** Il template ha un'area sola e sulla base solo `[Authorize]` (`Areas/AuthenticatedBaseController.cs:13`). Noi abbiamo tre profili: ogni area ha la propria base, derivata da `AuthenticatedBaseController`, con il ruolo.
```csharp
[Area("Capogruppo")]
[Authorize(Roles = Profili.Capogruppo)]
public partial class CapogruppoBaseController : AuthenticatedBaseController { }
```
Lo stesso vale per `SupervisoreBaseController` e `DipendenteBaseController`. I controller di un'area derivano dalla base della loro area. Unica eccezione: `RegistraMalattia` (`Supervisore/Assenze`) ha `[AllowAnonymous]` e controlla accesso e ruolo dentro l'azione, per rispondere 403 senza redirect.

Chi è autenticato ma ha il ruolo sbagliato va a `AccessDeniedPath = "/AccessoNegato/Index"` (`Startup.cs`, opzioni del cookie): `Features/AccessoNegato` risponde 403 con il menu del proprio profilo. Il template non imposta `AccessDeniedPath` (`Startup.cs:42-46`), perché non usa i ruoli.

**Non copiare.** D-07: `SignOutAsync` senza `await`. D-08: `try/catch (Exception) { throw; }` inutile e `.First()` sul claim che lancia se manca.

---

## 10. Login e cookie

**Che cosa fa.** Login con cookie. `LoginController` non deriva da `AuthenticatedBaseController` e ha solo `[Alerts] [ModelStateToTempData] [ResponseCache]`. Un login sbagliato non restituisce una vista: mette un errore nel `ModelState` e fa redirect al GET.

**Template** (`LoginController.cs:30-102`):
```csharp
// POST Login: ModelState valido -> Query(CheckLoginCredentialsQuery) -> LoginAndRedirect
// catch (LoginException e) -> ModelState.AddModelError("LoginError", e.Message) -> RedirectToAction(MVC.Login.Login())
// LoginAndRedirect: claims NameIdentifier + Email, SignInAsync con IsPersistent = rememberMe e scadenza 3 mesi
// POST Logout: SignOutAsync, Alerts.AddSuccess, redirect al login (form POST nascosto nel layout)
```

**Da noi.** La forma c'è già. **Tenere** `Url.IsLocalUrl(returnUrl)`, che il template non ha.

**Non copiare.** D-07, D-09, D-10, D-18.

---

## 11. Paginazione dei ViewModel

**Che cosa fa.** Ogni elenco ha un ViewModel che eredita da `PagingViewModel`, che porta pagina, dimensione, ordinamento e costruisce i link (prima, indietro, avanti, ultima, cambio dimensione, ordinamento per colonna con l'icona giusta). I filtri sono un `form method="get"` con `asp-for` sulle proprietà del ViewModel; «Azzera ricerca» è un form GET vuoto.

**Template** (`IndexViewModel.cs:12-19, :47-51`, `PagingViewModel.cs:13-185`, `Index.cshtml:44, :58-59, :103`):
```csharp
public class IndexViewModel : PagingViewModel { public string Filter { get; set; }
    public override IActionResult GetRoute() => MVC.Example.Users.Index(this).GetAwaiter().GetResult();   // <- D-03
    public string OrderbyUrl<TProperty>(IUrlHelper url, Expression<Func<UserIndexViewModel, TProperty>> expression) => base.OrderbyUrl(url, expression);
}
```
```cshtml
<partial name="@MVC.Shared.Views._PagingPartialFilter" model="Model" />   @* sopra la tabella *@
<th><a href="javascript:utilities.navigateUrlWithoutHystory('@(Model.OrderbyUrl(Url, r => r.Email))')">
    @ModelLocalizer["Email"]&nbsp;<span class="@Model.OrderbyCss(Context, r => r.Email)"></span></a></th>
<partial name="@MVC.Shared.Views._PagingPartial" model="Model" />          @* nel tfoot *@
```
Valori di default: pagina 1, 25 elementi, `{15, 25, 50, 100}`. L'ordinamento iniziale si imposta nel costruttore del figlio. Serve `SimplePropertyModelUnbinder` per ricostruire l'URL dal ViewModel (`MVC.X.Y(model)` → query string): registrato **una volta**, con attributi `[Include]`, `[ParseDate]`, `[IgnoreUnbind]` per collezioni, date ed esclusioni.

**Da noi.** Utenti (supervisore e capogruppo) e Ore hanno un ViewModel che eredita da `PagingViewModel`, i due partial e la `Query` con `Paging`; Ore non ha intestazioni ordinabili. `OrderBy`, `Page` e `PageSize` arrivano dall'indirizzo: `ToXxxQuery` riporta ai predefiniti i valori non ammessi. L'unbinder è registrato in un costruttore `static` del controller. `GetRoute()` usa `GetResult()` come il template: SG4MVC restituisce `Task.FromResult`, quindi non blocca.

**Non copiare.** D-12 (ordinamento vuoto), D-15 (`onit.navigate…`), D-21 (unbinder registrato a ogni richiesta). Nelle intestazioni non mettere l'indirizzo in `href="javascript:..."`: il browser lo decodifica e un apostrofo o una `&` nei filtri rompono il link; si usa `href="@url" onclick="utilities.navigateUrlWithoutHystory(this.href); return false;"`. Il `select` di `_PagingPartialFilter` non ha `name`: sta dentro il form dei filtri e non va inviato.

---

## 12. Eventi in tempo reale (SignalR)

**Che cosa fa.** Il controller riceve `IPublishDomainEvents` nel costruttore e, dopo un `Handle` riuscito, pubblica un **evento di dominio** (oggetto semplice). Il publisher lo inoltra al gruppo giusto; la pagina interessata si aggiorna.

**Template** (`UsersController.cs:72-78`, `SignalRPublishDomainEvents.cs:9-39`, `TemplateHub.cs:6-29`, `signalRConnectionManager.ts:3-119`):
```csharp
await _publisher.Publish(new NewMessageEvent { IdGroup = model.Id.Value, IdUser = model.Id.Value, IdMessage = Guid.NewGuid() });

public Task Publish(object evnt) {                                  // dispatch dinamico
    try { return ((dynamic)this).When((dynamic)evnt); }
    catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { return Task.CompletedTask; } }
public Task When(NewMessageEvent e) => GetTemplateGroup(e.IdGroup).NewMessage(e.IdUser, e.IdMessage);

[Authorize] public class TemplateHub : Hub<ITemplateClientEvent> {
    public async Task JoinGroup(Guid idGroup) => await Groups.AddToGroupAsync(Context.ConnectionId, idGroup.ToString());
    public async Task LeaveGroup(Guid idGroup) => await Groups.RemoveFromGroupAsync(Context.ConnectionId, idGroup.ToString()); }
```
Per ogni nuovo evento si aggiunge un overload `When(XEvent)`. Lato client, `SignalRConnectionManager` gestisce connessione, ingresso nel gruppo con `invoke(joinMethod, param)` e riconnessione automatica fino a 60 s, mostrando i div `#lostConnection` e `#lostConnectionManualRetry` della vista.

**Da noi.**
- Oggi 0 controller ricevono il publisher; 36 chiamate vanno a un `GetService<IPublishDomainEvents>()` nella base (può restituire `null` in silenzio); `pp-tempo-reale.ts` (~100 righe, debounce, polling a 30 s); i gruppi li decide il server dal claim del login.
- Dopo:
  ```csharp
  public TeamController(TeamService teamService, IPublishDomainEvents publisher) { ... }
  await _publisher.Publish(new HomeAggiornataEvent());
  ```
  ```typescript
  // una classe TypeScript per pagina, accanto alla vista
  module Supervisore.Home {
      export class indexVueModel {
          constructor(public hub: any, public model: Server.indexViewModel) {
              hub.on("HomeAggiornata", async () => { /* rileggi con utilities.getJsonT */ });
          }
      }
  }
  ```
- I gruppi sono tutti `Guid` e li sceglie il **client** con `JoinGroup(Guid)`.
- Gli eventi non portano dati sensibili: avvisano che qualcosa è cambiato, la pagina rilegge dal server con una GET autenticata.

**Non copiare.** D-17: `JoinGroup` non deve partire senza un `Guid` valido (per un record nuovo l'`Id` è vuoto). D-20: l'evento senza `When` va **loggato**, non ignorato in silenzio; il `catch` copre solo «nessun handler», non gli errori dentro il metodo.

---

## 13. Front-end per pagina: Seed JSON, classe TypeScript, Vue 2

**Che cosa fa.** Ogni pagina con comportamento ha: un `.ts` accanto alla vista, i dati iniziali nel markup (`Seed_JSON`), una `new Vue` che li prende. Le pagine senza interazione non hanno una sezione `scripts`.

**Template** (`Edit.cshtml:98-123`, `Edit.ts:1-10`):
```cshtml
@section scripts {
    <script src="/js/bundle-vue.js" asp-append-version="true"></script>
    <script src="~/Areas/Example/Users/Edit.js" asp-append-version="true"></script>
    <script type="application/json" id="Seed_JSON">@Html.Raw(Model.ToJson())</script>
    <script type="text/javascript">
        var editModel = new Example.Users.editVueModel(signalRManager.connection, JSON.parse(document.getElementById("Seed_JSON").innerText));
        var vueModel = new Vue({ el: '#pageId', data: editModel, computed: { } });
    </script>
}
```
```typescript
module Example.Users {
    export class editVueModel { constructor(public hub: any, public model: Example.Users.Server.editViewModel) { } }
}
```
Il costruttore con `public` rende `hub` e `model` i `data` di Vue. `tsconfig` ha `module: none`: niente `import`, namespace `module X.Y {}` globali. `#pageId` è l'id del `div` radice nel layout. Il `.js` compilato si serve da `/Areas/...` grazie al file provider composito.

**Da noi.** Vue **2** (non Vue 3: attenzione agli esempi online). Una classe per pagina; i quattro componenti Vue già esistenti (`pp-griglia`, `pp-pianificazione`, `pp-card-barca`, `pp-altezza`) restano; gli script inline nei layout vanno in `.ts`. Il `.js` generato si committa (serve Visual Studio per rigenerarlo).

**Non copiare.** D-24: il file provider del template serve `Areas` e tutta `node_modules` come file statici. Provato: i `.cs` e i `.cshtml` non escono (tipo di file sconosciuto), ma `.ts`, `.d.ts` e `.js.map` sì. Meglio limitare alle estensioni di front-end.

---

## 14. Utilità JavaScript globali (`utilities.*`)

**Che cosa fa.** Un namespace `utilities` in `site.ts` con le chiamate al server già pronte: `postJson/postJsonT`, `getJson/getJsonT` (con header `X-Requested-With: XMLHttpRequest`), `navigateUrlWithoutHystory`, `composeRelativeUrlWithParams`, `alertError/Info/Warning/Success` (che usano `Toastify`).

**Template** (`site.ts:3-173`). Si usa così, mai con `fetch` a mano:
```typescript
const dati = await utilities.getJsonT<MioDto>(url);
await utilities.postJson(url, { id: id });
utilities.alertSuccess("Fatto");
```

**Da noi.** Oggi `utilities.*` ha 0 usi e ci sono 10 `fetch` a mano. Dopo: tutte le chiamate passano da `utilities`. Il bundle `bundle-global.js` include `site.js`.

**Non copiare.** D-16: dentro `postJsonT`/`getJsonT` il template chiama `this.postJson`, ma `this` non è il namespace: chiamare `utilities.postJson` per nome. D-11: l'`alert*` mette il testo tra apici senza escape.

---

## 15. `Container.cs`, `Startup` e pipeline

**Che cosa fa.** `Container.RegisterTypes` è l'**unico** punto che registra i servizi applicativi. Il `DbContext` si registra a parte in `Startup`.

**Template** (`Container.cs:9-16`, `Startup.cs:35-117`):
```csharp
container.AddScoped<SharedService>();
container.AddScoped<IPublishDomainEvents, SignalrPublishDomainEvents>();
```
Ordine della pipeline: `UseExceptionHandler`/`UseHsts`/`UseHttpsRedirection` fuori da Development, `UseRequestLocalization`, `UseRouting`, `UseSession`, `UseAuthentication`, `UseAuthorization`, file provider, `UseStaticFiles`, `UseEndpoints` (hub, rotta area, rotta `default`).

**Prima della #199.** La classe `Container` era `partial`. Il file principale chiamava dieci metodi `RegistraX`, ciascuno definito nel proprio file `Container.<Funzione>.cs`.

**Implementazione attuale.** La PR #209 ha riunito le registrazioni in un solo file, `src/PortPlanner.Web/Container.cs`. La classe `Container` è statica e la sua definizione è interamente in quel file. Il metodo pubblico statico `RegisterTypes(IServiceCollection container)` contiene tutte le registrazioni applicative, raggruppate per funzione. `Startup` chiama il metodo e registra separatamente il `PortPlannerDbContext`.

Si contano **15 registrazioni**. Le 13 registrazioni scoped comprendono `SharedService` e l'associazione da `IPublishDomainEvents` a `SignalrPublishDomainEvents`. I due singleton sono `TeamUndoStore` e `AnnullaSlotStore`; `TeamMutationGate.Shared` non è registrato nel container.

**Rotte (scelta voluta).** Il template registra una rotta per area, con il nome dell'area scritto nel pattern (`Startup.cs:115`):
```csharp
endpoints.MapAreaControllerRoute("Example", "Example", "Example/{controller=Users}/{action=Index}/{id?}");
```
Noi usiamo una rotta unica per le tre aree, seguita dalla `default` del login:
```csharp
endpoints.MapControllerRoute("aree", "{area:exists}/{controller=Home}/{action=Index}");
endpoints.MapControllerRoute("default", "{controller=Login}/{action=Login}");
```
La rotta non ha `{id?}`: gli identificativi passano nella query string. Una nuova area non richiede una nuova rotta.

**Non copiare.** D-18 (pagina `/Home/Error`), D-23 (titolo `PortPlanner`), D-24 (file provider).

---

## 16. `Orologio` e tempo

**Che cosa fa.** Il template non ha un orologio: usa l'ora di sistema. Da noi `Orologio` è una classe statica in `Infrastructure/` che dà l'istante e il giorno **nel fuso del porto**, qualunque sia il fuso del server.

**Da noi.** `Orologio.Adesso`, `Orologio.Oggi`, `Orologio.OggiAl(istante)`: un solo modo di leggere l'ora, **niente `TimeProvider` iniettato** nei controller. Nei test non si sostituisce l'ora: si calcolano le date da `Orologio.Oggi` (settimana corrente, mese precedente) e il seed è già relativo a oggi.

`TeamUndoStore` e `AnnullaSlotStore` hanno un costruttore con `Func<DateTimeOffset>` (di default `Orologio.Adesso`) solo per far scadere i gettoni nei test.

**Non copiare.** `DateTime.Now`/`DateTime.UtcNow` sparsi: si passa sempre da `Orologio`.

---

## 17. Serializzazione delle scritture (gate)

**Che cosa fa.** Il template non ha niente di simile; con EF InMemory due scritture concorrenti possono sovrapporsi, quindi il progetto tiene un gate **ridotto**.

**Da noi.** Un semaforo statico `TeamMutationGate.Shared`, non iniettato:
```csharp
using var accesso = await TeamMutationGate.Shared.EntraAsync();   // IDisposable: il semaforo si libera a fine blocco
/* scrittura */
```
`SalvaSlot` incrementa il contatore di versione degli slot interessati anche se il salvataggio fallisce. Nessuna dipendenza nel costruttore del servizio.

**Attenzione.** Un contatore statico condiviso può dare problemi con i test in parallelo (xUnit esegue in parallelo le classi): controllarlo quando si tocca il gate.

---

## 18. Localizzazione

**Che cosa fa.** `AddViewLocalization` + `AddDataAnnotationsLocalization(SharedResource)`; le **chiavi sono i testi italiani**; le traduzioni stanno in `*.en.resx`. Nelle viste: `@inject IHtmlLocalizer<SharedResource> SharedLocalizer` e `@SharedLocalizer["Esci"]`.

**Da noi.** `SharedLocalizer` su layout, navigazione e paginazione; nelle intestazioni di colonna `ModelLocalizer` legato al ViewModel della vista, come nel template (senza `.en.resx` per vista: le traduzioni si aggiungono quando servono). I partial basati su DTO non hanno un ViewModel e usano `SharedLocalizer`. `SharedResource.en.resx` ha le sole chiavi usate. I messaggi di `Alerts`, i titoli delle viste e le eccezioni restano stringhe italiane fisse (come nel template, che non le traduce). Come nel template, `HomeController.ChangeLanguageTo` scrive il cookie di cultura ma nessuna view lo chiama e l'unica cultura è `it-it`: l'inglese è solo predisposto. Il ritorno è limitato alle pagine del sito, anche senza `Referer` (D-19).

---

## 19. Stile: Bootstrap e SCSS

**Che cosa fa.** `site.scss` importa `site.variables.scss`, poi `bootstrap.scss` da `node_modules`, poi `site.layout.scss`. Compilato in `site.css` e incluso nel bundle.

**Da noi.** Solo **Bootstrap 5.3.3 dal pacchetto npm**: niente CDN, altre versioni, altri framework CSS, jQuery o Bootstrap-Vue. Personalizzazioni in `site.variables.scss` e `site.scss`, mai in `node_modules/` né con stili sparsi nelle view. I componenti si fanno con le classi Bootstrap. SCSS minimo (circa 500-700 righe: griglia di pianificazione, shell mobile del Dipendente); via i file senza regole e gli `@import` ripetuti. Primario `#0D6EFD`, raggio 6 px.

---

## 20. Struttura delle cartelle e delle view

**Template.** Core: `Services/<Gruppo>/<Entità>.cs` + `.Queries.cs` + `.Commands.cs` + `_XService.cs`, `Infrastructure/`. Web: `Areas/<Area>/<Controller>/` con controller, ViewModel, vista e `.ts` insieme; `Features/<Controller>/` per i controller senza area; `Views/Shared/` per layout e partial; `Infrastructure/`, `SignalR/`, `wwwroot/{css,js,images}`. Le view **non** stanno in `Views/` ma accanto al controller. `_ViewStart` imposta `Layout = "_Layout"`, che a sua volta imposta `_LayoutHtml`. Sezioni: `pageTitle`, `pageSubtitle`, `scripts`, `styles`.

**Da noi.** È già così. Nuova entità: un file in `Services/<Gruppo>/`, aggiunta al seed. Nuovo controller: derivare da `AuthenticatedBaseController`, `partial`, azioni `public virtual`.

---

## Prima di aprire la PR: lista di controllo

- [ ] Ho riletto la sezione di questa guida per il pattern che cambio, e ho rifatto i conteggi.
- [ ] Ho toccato **solo** i file della lista nell'issue.
- [ ] Nessuno dei difetti D-xx della tabella è entrato nel mio codice.
- [ ] `dotnet build src/PortPlanner.sln` con **0 avvisi** e `dotnet test` verde (il numero di test non deve calare).
- [ ] Ho provato l'app nel browser (`npm install`, `dotnet run`) con i profili coinvolti.
- [ ] Se ho cambiato una regola di dominio, ho aggiornato `docs/` nella stessa PR.
- [ ] Se ho toccato `.ts`, `.scss` o un ViewModel con `.d.ts`, ho rigenerato e committato anche i file generati.
- [ ] Commit in Conventional Commits, una riga, nessun file generato dimenticato.
