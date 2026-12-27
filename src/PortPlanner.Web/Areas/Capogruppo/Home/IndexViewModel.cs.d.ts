//#hash:dzunmTfHDEQ=
declare module server {
	/** Gli indirizzi delle pagine raggiunte dalla Home. Arrivano da fuori, così il modello si prova senza avviare l'app. */
	interface indirizziHome {
		sito: any;
		barca: any;
		slot: any;
	}
	/** Quello che la griglia del capogruppo ha in più rispetto a quella comune. */
	interface rigaCapogruppoViewModel extends PortPlanner.Griglia.Server.rigaGrigliaViewModel {
		attenuata: boolean;
	}
	interface cellaCapogruppoViewModel extends PortPlanner.Griglia.Server.cellaGrigliaViewModel {
		/** Quattro, nell'ordine della giornata, oppure nessuno se nel giorno non c'è niente da mostrare. */
		segmenti: server.segmentoViewModel[];
		/** Per esempio "1 slot · 2 da scegliere". */
		riepilogo: string;
	}
	interface segmentoViewModel {
		stato: string;
		icona: string;
		/** Solo per gli slot di un altro team, per esempio "T1". */
		sigla: string;
		descrizione: string;
		/** Vuoto se lo slot non si apre. */
		url: string;
	}
}
declare module Capogruppo.Home.Server {
	/** La Live home del capogruppo: Vista Live, riquadri e griglia con la programmazione del suo team. */
	interface homeIndexViewModel {
		urlDati: string;
		sitiAdesso: Capogruppo.Home.Server.sitoAdessoViewModel[];
		griglia: PortPlanner.Griglia.Server.periodoGrigliaViewModel;
		/** Vuoto se non ci sono turni in programma. */
		prossimoTurno: string;
		/** Vuoto se in questo momento il team non lavora. */
		adessoInTurno: string;
		daPianificare: Capogruppo.Home.Server.daPianificareViewModel[];
	}
	interface daPianificareViewModel {
		testo: string;
		url: string;
	}
	interface sitoAdessoViewModel {
		sito: string;
		/** Vuoto se oggi il sito è libero. */
		barca: string;
		url: string;
		evidenziata: boolean;
		etichetta: string;
	}
}
