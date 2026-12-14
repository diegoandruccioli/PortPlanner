"use strict";
// La griglia sito per giorno: intestazione dei giorni, una riga per sito, barre delle barche e celle.
// Il contenuto delle celle lo decide la pagina con lo slot "cella".
// "compatta" stringe le colonne per le viste lunghe; "periodo" compare sotto, quando c'è da scorrere di lato.
// Il link che apre la cella la copre per intero; il marcatore del capogruppo assente gli sta sopra e mostra la sua nota al clic.
// La griglia arriva al massimo al fondo della finestra: se i siti non ci stanno si scorre al suo interno.
Vue.component("pp-griglia", {
    mixins: [ppAltezzaGriglia],
    props: {
        colonne: { type: Array, required: true },
        righe: { type: Array, required: true },
        compatta: { type: Boolean, default: false },
        periodo: { type: String, default: null },
        // Su finestre basse restano comunque l'intestazione e due siti.
        altezzaMinima: { type: Number, default: 220 }
    },
    mounted: function () {
        // Un solo gestore per tutte le note: i pulsanti si creano e spariscono con le celle.
        this.note = new bootstrap.Popover(this.$el, { selector: "[data-nota]", trigger: "focus", container: "body", placement: "top" });
    },
    beforeDestroy: function () {
        this.note.dispose();
    },
    template: `
        <div>
        <div ref="area" class="pp-griglia" :class="{ 'pp-griglia-compatta': compatta }" :style="{ '--pp-colonne': colonne.length }">
            <div class="pp-griglia-riga pp-griglia-testata">
                <div class="pp-griglia-sito"></div>
                <div v-for="(c, i) in colonne" :key="'giorno' + i" class="pp-griglia-giorno small fw-bold"
                     :class="{ 'text-bg-primary rounded-top': c.oggi, 'pp-non-feriale': c.nonFeriale && !c.oggi }"
                     :title="c.nomeFestivo">
                    <template v-if="compatta">
                        {{ c.numero }}
                        <span class="d-block fw-normal pp-griglia-sigla">{{ c.sigla }}</span>
                    </template>
                    <template v-else>
                        {{ c.etichetta }}
                        <span v-if="c.oggi" class="d-block fw-normal">Oggi</span>
                    </template>
                    <i v-if="c.nomeFestivo" class="fa-solid fa-calendar-day pp-icona-festivo" aria-hidden="true"></i>
                    <span v-if="c.nomeFestivo" class="visually-hidden">Festivo: {{ c.nomeFestivo }}</span>
                </div>
            </div>
            <div v-for="riga in righe" :key="riga.nome" class="pp-griglia-riga" :class="{ 'pp-griglia-attenuata': riga.attenuata }">
                <div class="pp-griglia-sito small fw-bold">{{ riga.nome }}</div>
                <div v-for="(cella, i) in riga.celle" :key="'cella' + i"
                     class="pp-griglia-cella"
                     :class="{ 'bg-primary-subtle': cella.evidenziata, 'pp-non-feriale': colonne[i].nonFeriale && !cella.evidenziata }"
                     :style="{ gridColumn: i + 2 }">
                    <a v-if="cella.url" class="pp-griglia-apri" :href="cella.url" :title="cella.descrizione" :aria-label="cella.descrizione"></a>
                    <slot name="cella" :cella="cella"></slot>
                    <button v-if="cella.capogruppoAssente" type="button" class="pp-griglia-marcatore" data-nota tabindex="0"
                            :data-bs-content="cella.capogruppoAssente" :aria-label="cella.capogruppoAssente"
                            @keydown.esc="$event.target.blur()">
                        <i class="fa-solid fa-triangle-exclamation" aria-hidden="true"></i>
                    </button>
                </div>
                <component :is="barra.url ? 'a' : 'div'" v-for="barra in riga.barre" :key="'barra' + barra.inizio" :href="barra.url"
                           :title="barra.etichetta" :aria-label="barra.url ? barra.etichetta : null"
                           class="pp-griglia-barra badge text-start text-truncate text-decoration-none"
                           :class="barra.secondaria ? 'text-bg-secondary' : 'text-bg-primary'"
                           :style="{ gridColumn: (barra.inizio + 2) + ' / span ' + barra.durata }">
                    <i class="fa-solid fa-ship" aria-hidden="true"></i>&nbsp;{{ barra.etichetta }}
                </component>
            </div>
        </div>
        <p v-if="periodo && daScorrere" class="pp-griglia-scorri small text-secondary text-end mt-1 mb-0">
            scorri <i class="fa-solid fa-arrow-right" aria-hidden="true"></i> &middot; {{ periodo }}
        </p>
        </div>`
});
//# sourceMappingURL=pp-griglia.js.map