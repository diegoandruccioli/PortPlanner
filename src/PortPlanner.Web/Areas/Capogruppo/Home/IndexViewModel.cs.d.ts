declare module Capogruppo.Home.Server {
    interface indexViewModel {
        urlDati: string;
        sitiAdesso: sitoAdessoViewModel[];
        griglia: PortPlanner.Griglia.Server.periodoGrigliaViewModel;
        prossimoTurno: string | null;
        adessoInTurno: string | null;
        daPianificare: daPianificareViewModel[];
    }
    interface sitoAdessoViewModel {
        sito: string;
        barca: string | null;
        url: string;
        evidenziata: boolean;
        etichetta: string | null;
    }
    interface daPianificareViewModel {
        testo: string;
        url: string;
    }
}
