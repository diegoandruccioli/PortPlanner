"use strict";
// Il comportamento comune alle griglie: arrivano al massimo al fondo della finestra e, quando c'è da
// scorrere di lato, lo segnalano. La griglia ha ref="area"; "altezzaMinima" vale sulle finestre basse.
const ppAltezzaGriglia = {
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
            // Per difetto e con un pixel di scarto: con lo zoom le misure hanno decimali e la pagina scorrerebbe.
            area.style.maxHeight = Math.max(Math.floor(window.innerHeight - sopra - sotto) - 1, this.altezzaMinima) + "px";
        }
    }
};
//# sourceMappingURL=pp-altezza.js.map