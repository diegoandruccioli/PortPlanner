"use strict";
// La griglia della Pianificazione: giorni sulle colonne; ogni sito ha la riga delle barche e una riga per slot.
// Sopra ci sono i filtri, che attenuano le celle escluse. Filtri e punto di scorrimento restano ricordati
// nella scheda del browser, così tornando da un dettaglio la griglia è come la si è lasciata.
Vue.component("pp-pianificazione", {
    mixins: [ppAltezzaGriglia],
    props: {
        colonne: { type: Array, required: true },
        siti: { type: Array, required: true },
        periodo: { type: String, default: null },
        // Le voci (id e nome) del menu "Team"; senza, il menu non compare.
        team: { type: Array, default: () => [] },
        // Su finestre basse restano comunque l'intestazione e circa due siti.
        altezzaMinima: { type: Number, default: 440 }
    },
    data: function () {
        return { teamScelto: "", soloAnomalie: false };
    },
    created: function () {
        const salvato = this.leggiStato();
        this.teamScelto = this.team.some(t => t.id === salvato.team) ? salvato.team : "";
        this.soloAnomalie = salvato.anomalie === true;
    },
    mounted: function () {
        // Un solo gestore per tutte le note: i pulsanti si creano e spariscono con le celle.
        this.note = new bootstrap.Popover(this.$el, { selector: "[data-nota]", trigger: "focus", container: "body", placement: "top" });
        // Dopo la misura dell'altezza, altrimenti non c'è ancora niente da scorrere.
        // Cambiando periodo si riparte dall'inizio: il punto salvato era di un altro periodo.
        const salvato = this.leggiStato();
        const stessoPeriodo = salvato.periodo === this.periodo;
        this.$nextTick(() => {
            this.$refs.area.scrollLeft = stessoPeriodo ? salvato.x || 0 : 0;
            this.$refs.area.scrollTop = stessoPeriodo ? salvato.y || 0 : 0;
        });
    },
    beforeDestroy: function () {
        this.note.dispose();
    },
    watch: {
        teamScelto: function () { this.salvaStato(); },
        soloAnomalie: function () { this.salvaStato(); }
    },
    methods: {
        // La memoria del browser può non esserci: in quel caso la pagina funziona lo stesso.
        leggiStato: function () {
            var _a;
            try {
                return JSON.parse((_a = sessionStorage.getItem("pp-pianificazione")) !== null && _a !== void 0 ? _a : "null") || {};
            }
            catch {
                return {};
            }
        },
        salvaStato: function () {
            const area = this.$refs.area;
            try {
                sessionStorage.setItem("pp-pianificazione", JSON.stringify({
                    team: this.teamScelto, anomalie: this.soloAnomalie, periodo: this.periodo, x: area.scrollLeft, y: area.scrollTop
                }));
            }
            catch {
            }
        },
        filtrata: function () {
            return this.teamScelto !== "" || this.soloAnomalie;
        },
        // Con entrambi i filtri la cella deve rispettarli tutti e due.
        scelta: function (cella) {
            return !!cella.team
                && (this.teamScelto === "" || cella.teamId === this.teamScelto)
                && (!this.soloAnomalie || cella.anomalie.length > 0);
        },
        classi: function (cella, colonna) {
            const evidente = this.teamScelto !== "" && this.scelta(cella);
            return {
                // Sabato, domenica e festivi: lo sfondo indaco c'è solo dove la cella non ha già un colore di stato.
                "pp-non-feriale": colonna.nonFeriale && !cella.team && !cella.nonLavorativo
                    && cella.stato !== "da-scegliere" && cella.stato !== "altro-team" && cella.stato !== "non-lavorativo",
                "bg-primary-subtle text-primary-emphasis": cella.team && !evidente && cella.stato !== "altro-team",
                "text-bg-primary": evidente,
                "pp-piano-attenuata": this.filtrata() && !!cella.team && !this.scelta(cella),
                "pp-slot-bloccato": !cella.team && cella.nonLavorativo,
                // Nella Pianificazione del capogruppo: gli slot da scegliere e quelli degli altri team hanno il loro aspetto.
                "pp-segmento-da-scegliere": cella.stato === "da-scegliere",
                "pp-segmento-altro-team": cella.stato === "altro-team"
            };
        }
    },
    template: `
        <div>
        <div class="d-flex flex-wrap align-items-center gap-2 mb-3">
            <select v-if="team.length" v-model="teamScelto" class="form-select w-auto" aria-label="Evidenzia un team">
                <option value="">Team: tutti</option>
                <option v-for="voce in team" :key="voce.id" :value="voce.id">Team: {{ voce.nome }}</option>
            </select>
            <button type="button" class="btn rounded-pill" :class="soloAnomalie ? 'btn-primary' : 'btn-outline-primary'"
                    :aria-pressed="soloAnomalie ? 'true' : 'false'" @click="soloAnomalie = !soloAnomalie">
                <i class="fa-solid" :class="soloAnomalie ? 'fa-check' : 'fa-triangle-exclamation'" aria-hidden="true"></i>&nbsp;Solo con anomalie
            </button>
            <span class="text-secondary ms-2">{{ periodo }}</span>
        </div>
        <div ref="area" class="pp-piano" :style="{ '--pp-colonne': colonne.length }" @scroll.passive="salvaStato">
            <div class="pp-piano-blocco pp-piano-testata">
                <div class="pp-piano-angolo"></div>
                <div v-for="(c, i) in colonne" :key="'giorno' + i" class="pp-piano-giorno small fw-bold"
                     :class="{ 'text-bg-primary rounded-top': c.oggi, 'pp-non-feriale': c.nonFeriale && !c.oggi }"
                     :title="c.nomeFestivo">
                    {{ c.numero }}
                    <span class="d-block fw-normal pp-piano-minuto">{{ c.sigla }}</span>
                    <i v-if="c.nomeFestivo" class="fa-solid fa-calendar-day pp-icona-festivo" aria-hidden="true"></i>
                    <span v-if="c.nomeFestivo" class="visually-hidden">Festivo: {{ c.nomeFestivo }}</span>
                </div>
            </div>
            <div v-for="sito in siti" :key="sito.nome" class="pp-piano-blocco">
                <div class="pp-piano-sito small fw-bold">{{ sito.nome }}</div>
                <div class="pp-piano-orario pp-piano-riga-barche"></div>
                <div v-for="(c, i) in colonne" :key="'sfondo' + i" class="pp-piano-sfondo" aria-hidden="true"
                     :class="{ 'pp-non-feriale': c.nonFeriale }" :style="{ gridColumn: i + 3 }"></div>
                <a v-for="(barra, b) in sito.barre" :key="b" :href="barra.url" :title="barra.etichetta" :aria-label="barra.etichetta"
                   class="pp-piano-barra badge text-start text-truncate text-decoration-none"
                   :class="barra.secondaria ? 'text-bg-secondary' : 'text-bg-primary'"
                   :style="{ gridColumn: (barra.inizio + 3) + ' / span ' + barra.durata }">
                    <i class="fa-solid fa-ship" aria-hidden="true"></i>&nbsp;{{ barra.etichetta }}
                </a>
                <template v-for="(riga, r) in sito.righe">
                    <div class="pp-piano-orario text-secondary pp-piano-minuto" :key="'orario' + r" :style="{ gridRow: r + 2 }">{{ riga.orario }}</div>
                    <div v-for="(cella, i) in riga.celle" :key="r + '-' + i" class="pp-piano-cella small" :class="classi(cella, colonne[i])"
                         :style="{ gridRow: r + 2, gridColumn: i + 3 }">
                        <a v-if="cella.url" class="pp-piano-apri" :href="cella.url" :title="cella.descrizione" :aria-label="cella.descrizione"></a>
                        <span v-else class="visually-hidden">{{ cella.descrizione }}</span>
                        <i v-if="cella.stato === 'da-scegliere'" class="fa-solid fa-plus" aria-hidden="true"></i>
                        <span v-if="cella.team" class="pp-piano-sigla fw-bold text-truncate mw-100" aria-hidden="true">{{ cella.team }}</span>
                        <span v-if="cella.daSupervisore || cella.anomalie.length" class="d-flex">
                            <button v-if="cella.daSupervisore" type="button" class="pp-piano-icona" data-nota tabindex="0"
                                    data-bs-content="Assegnato dal supervisore" aria-label="Assegnato dal supervisore"
                                    @keydown.esc="$event.target.blur()">
                                <i class="fa-solid fa-shield-halved" aria-hidden="true"></i>
                            </button>
                            <button v-if="cella.anomalie.length" type="button" class="pp-piano-icona" data-nota tabindex="0"
                                    :data-bs-content="cella.anomalie.join('; ')" :aria-label="'Anomalie: ' + cella.anomalie.join('; ')"
                                    @keydown.esc="$event.target.blur()">
                                <i class="fa-solid fa-triangle-exclamation" :class="{ 'text-warning-emphasis': !(teamScelto && scelta(cella)) }" aria-hidden="true"></i>
                            </button>
                        </span>
                    </div>
                </template>
            </div>
        </div>
        <p v-if="periodo && daScorrere" class="pp-griglia-scorri small text-secondary text-end mt-1 mb-0">
            scorri <i class="fa-solid fa-arrow-right" aria-hidden="true"></i> &middot; {{ periodo }}
        </p>
        </div>`
});
//# sourceMappingURL=pp-pianificazione.js.map