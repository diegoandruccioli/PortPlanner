"use strict";
// La griglia sito per giorno: intestazione dei giorni, una riga per sito, barre delle barche e celle.
// Il contenuto delle celle lo decide la pagina con lo slot "cella".
// "compatta" stringe le colonne per le viste lunghe; "periodo" compare sotto, quando c'è da scorrere di lato.
// La griglia arriva al massimo al fondo della finestra: se i siti non ci stanno si scorre al suo interno.
Vue.component("pp-griglia", {
    props: {
        colonne: { type: Array, required: true },
        righe: { type: Array, required: true },
        compatta: { type: Boolean, default: false },
        periodo: { type: String, default: null }
    },
    data: function () {
        return { daScorrere: false };
    },
    mounted: function () {
        window.addEventListener("resize", this.misura);
        this.$nextTick(this.misura);
    },
    updated: function () {
        this.$nextTick(this.misura);
    },
    beforeDestroy: function () {
        window.removeEventListener("resize", this.misura);
    },
    methods: {
        misura: function () {
            const area = this.$refs.area;
            if (!area)
                return;
            this.limitaAltezza(area);
            this.daScorrere = area.scrollWidth > area.clientWidth;
        },
        // Lo stile va direttamente sull'elemento: con un dato di Vue la misura richiamerebbe se stessa.
        limitaAltezza: function (area) {
            const posto = area.getBoundingClientRect();
            // Posizione nella pagina, non nella finestra: così non cambia mentre si scorre.
            const sopra = posto.top + window.scrollY;
            // Quello che resta sotto la griglia: la riga "scorri" e i margini fino alla fine del contenuto.
            const contenuto = area.closest("main");
            const sotto = contenuto ? contenuto.getBoundingClientRect().bottom - posto.bottom : 0;
            // Su finestre basse restano comunque l'intestazione e due siti.
            const minimo = 220;
            // Per difetto e con un pixel di scarto: con lo zoom le misure hanno decimali e la pagina scorrerebbe.
            area.style.maxHeight = Math.max(Math.floor(window.innerHeight - sopra - sotto) - 1, minimo) + "px";
        }
    },
    template: `
        <div>
        <div ref="area" class="pp-griglia" :class="{ 'pp-griglia-compatta': compatta }" :style="{ '--pp-colonne': colonne.length }">
            <div class="pp-griglia-riga pp-griglia-testata">
                <div class="pp-griglia-sito"></div>
                <div v-for="(c, i) in colonne" :key="'giorno' + i" class="pp-griglia-giorno small fw-bold"
                     :class="{ 'text-bg-primary rounded-top': c.oggi }">
                    <template v-if="compatta">
                        {{ c.numero }}
                        <span class="d-block fw-normal pp-griglia-sigla">{{ c.sigla }}</span>
                    </template>
                    <template v-else>
                        {{ c.etichetta }}
                        <span v-if="c.oggi" class="d-block fw-normal">Oggi</span>
                    </template>
                </div>
            </div>
            <div v-for="riga in righe" :key="riga.nome" class="pp-griglia-riga">
                <div class="pp-griglia-sito small fw-bold">{{ riga.nome }}</div>
                <component :is="cella.url ? 'a' : 'div'" v-for="(cella, i) in riga.celle" :key="'cella' + i"
                           :href="cella.url" :title="cella.url ? cella.descrizione : null" :aria-label="cella.url ? cella.descrizione : null"
                           class="pp-griglia-cella" :class="{ 'bg-primary-subtle': cella.evidenziata }"
                           :style="{ gridColumn: i + 2 }">
                    <slot name="cella" :cella="cella"></slot>
                </component>
                <a v-for="barra in riga.barre" :key="barra.url" :href="barra.url" :title="barra.etichetta" :aria-label="barra.etichetta"
                   class="pp-griglia-barra badge text-bg-primary text-start text-truncate text-decoration-none"
                   :style="{ gridColumn: (barra.inizio + 2) + ' / span ' + barra.durata }">
                    <i class="fa-solid fa-ship" aria-hidden="true"></i>&nbsp;{{ barra.etichetta }}
                </a>
            </div>
        </div>
        <p v-if="periodo && daScorrere" class="pp-griglia-scorri small text-secondary text-end mt-1 mb-0">
            scorri <i class="fa-solid fa-arrow-right" aria-hidden="true"></i> &middot; {{ periodo }}
        </p>
        </div>`
});
//# sourceMappingURL=pp-griglia.js.map