import { createContext, useContext, useEffect, useState } from 'react';
import {
  applyPreferencesToDom,
  DEFAULT_PREFS,
  getInitialViewFromQuery,
  registerBridgeReceiver,
  sendAction,
  type SwkPreferences,
} from './bridge';
import { tr } from './i18n';
import { LatheView, type LatheState } from './views/LatheView';
import { VendingView, type VendingState } from './views/VendingView';
import { ChemDispenserView, type ChemDispenserState } from './views/ChemDispenserView';
import { ApcView, type ApcState } from './views/ApcView';
import { VoteCallView, type VoteCallState } from './views/VoteCallView';
import { AdminMenuView, type AdminMenuState } from './views/AdminMenuView';
import { GasAnalyzerView, type GasAnalyzerState } from './views/GasAnalyzerView';
import { MicrowaveView, type MicrowaveState } from './views/MicrowaveView';
import { ReagentGrinderView, type ReagentGrinderState } from './views/ReagentGrinderView';
import { BatteryView, type BatteryState } from './views/BatteryView';
import { GasCanisterView, type GasCanisterState } from './views/GasCanisterView';
import { ChemMasterView, type ChemMasterState } from './views/ChemMasterView';
import { GasPumpView, type GasPumpState } from './views/GasPumpView';
import { GasFilterView, type GasFilterState } from './views/GasFilterView';
import { GasMixerView, type GasMixerState } from './views/GasMixerView';
import { GasRegulatorView, type GasRegulatorState } from './views/GasRegulatorView';
import { GasThermoView, type GasThermoState } from './views/GasThermoView';
import { SpaceHeaterView, type SpaceHeaterState } from './views/SpaceHeaterView';
import { SolarControlView, type SolarControlState } from './views/SolarControlView';
import { PortableGeneratorView, type PortableGeneratorState } from './views/PortableGeneratorView';
import { WiresView, type WiresState } from './views/WiresView';
import { DisposalUnitView, type DisposalUnitState } from './views/DisposalUnitView';
import { DisposalTagView, type DisposalTagState } from './views/DisposalTagView';
import { MailingUnitView, type MailingUnitState } from './views/MailingUnitView';
import { AccessConfigView, type AccessConfigState } from './views/AccessConfigView';
import { TransferAmountView, type TransferAmountState } from './views/TransferAmountView';
import { PowerChargeView, type PowerChargeState } from './views/PowerChargeView';
import { RingerView, type RingerState } from './views/RingerView';

export interface SpriteVersionMap {
  entities: Record<string, number>;
  protos: Record<string, number>;
}

const SpriteContext = createContext<SpriteVersionMap>({ entities: {}, protos: {} });
export const useSprites = () => useContext(SpriteContext);

export function App() {
  const [prefs, setPrefs] = useState<SwkPreferences>(DEFAULT_PREFS);
  const [view, setView] = useState<string>(() => getInitialViewFromQuery());
  const [stateData, setStateData] = useState<unknown>(null);
  const [sprites, setSprites] = useState<SpriteVersionMap>({ entities: {}, protos: {} });

  useEffect(() => {
    applyPreferencesToDom(prefs);
  }, [prefs]);

  useEffect(() => {
    const unregister = registerBridgeReceiver((envelope) => {
      if (envelope.type === 'prefs' && envelope.prefs) {
        setPrefs((prev) => ({
          ...prev,
          ...envelope.prefs,
        }));
      } else if (envelope.type === 'state') {
        if (envelope.view) setView(envelope.view);
        if (envelope.data !== undefined) setStateData(envelope.data);
      } else if (envelope.type === 'sprite' && envelope.key) {
        const key = envelope.key;
        const v = envelope.v ?? Date.now();
        setSprites((prev) => ({
          ...prev,
          entities: { ...prev.entities, [key]: v },
        }));
      } else if (envelope.type === 'proto_sprite' && envelope.id) {
        const id = envelope.id;
        const v = envelope.v ?? Date.now();
        setSprites((prev) => ({
          ...prev,
          protos: { ...prev.protos, [id]: v },
        }));
      }
    });

    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key !== 'Escape') return;
      if (document.querySelector('[role="dialog"][aria-modal="true"]')) return;
      const active = document.activeElement as HTMLElement | null;
      if (active && (active.tagName === 'INPUT' || active.tagName === 'TEXTAREA' || active.tagName === 'SELECT')) {
        active.blur();
        return;
      }
      sendAction('__close');
    };

    window.addEventListener('keydown', onKeyDown);
    return () => {
      window.removeEventListener('keydown', onKeyDown);
      unregister();
    };
  }, []);

  const renderView = () => {
    if (!stateData) {
      return (
        <div className="swk-empty" style={{ flex: 1 }}>
          {tr(prefs.lang, 'loading')}
        </div>
      );
    }

    switch (view) {
      case 'lathe':
        return <LatheView data={stateData as LatheState} lang={prefs.lang} />;
      case 'vending':
        return <VendingView data={stateData as VendingState} lang={prefs.lang} />;
      case 'chem_dispenser':
        return <ChemDispenserView data={stateData as ChemDispenserState} lang={prefs.lang} />;
      case 'apc':
        return <ApcView data={stateData as ApcState} lang={prefs.lang} />;
      case 'vote_call':
        return <VoteCallView data={stateData as VoteCallState} lang={prefs.lang} />;
      case 'admin_menu':
        return <AdminMenuView data={stateData as AdminMenuState} lang={prefs.lang} />;
      case 'gas_analyzer':
        return <GasAnalyzerView data={stateData as GasAnalyzerState} lang={prefs.lang} />;
      case 'microwave':
        return <MicrowaveView data={stateData as MicrowaveState} lang={prefs.lang} />;
      case 'reagent_grinder':
        return <ReagentGrinderView data={stateData as ReagentGrinderState} lang={prefs.lang} />;
      case 'battery':
        return <BatteryView data={stateData as BatteryState} lang={prefs.lang} />;
      case 'gas_canister':
        return <GasCanisterView data={stateData as GasCanisterState} lang={prefs.lang} />;
      case 'chem_master':
        return <ChemMasterView data={stateData as ChemMasterState} lang={prefs.lang} />;
      case 'gas_pump':
        return <GasPumpView data={stateData as GasPumpState} lang={prefs.lang} />;
      case 'gas_filter':
        return <GasFilterView data={stateData as GasFilterState} lang={prefs.lang} />;
      case 'gas_mixer':
        return <GasMixerView data={stateData as GasMixerState} lang={prefs.lang} />;
      case 'gas_regulator':
        return <GasRegulatorView data={stateData as GasRegulatorState} lang={prefs.lang} />;
      case 'gas_thermo':
        return <GasThermoView data={stateData as GasThermoState} lang={prefs.lang} />;
      case 'space_heater':
        return <SpaceHeaterView data={stateData as SpaceHeaterState} lang={prefs.lang} />;
      case 'solar_control':
        return <SolarControlView data={stateData as SolarControlState} lang={prefs.lang} />;
      case 'portable_generator':
        return <PortableGeneratorView data={stateData as PortableGeneratorState} lang={prefs.lang} />;
      case 'wires':
        return <WiresView data={stateData as WiresState} lang={prefs.lang} />;
      case 'disposal_unit':
        return <DisposalUnitView data={stateData as DisposalUnitState} lang={prefs.lang} />;
      case 'disposal_tag':
        return <DisposalTagView data={stateData as DisposalTagState} lang={prefs.lang} />;
      case 'mailing_unit':
        return <MailingUnitView data={stateData as MailingUnitState} lang={prefs.lang} />;
      case 'access_config':
        return <AccessConfigView data={stateData as AccessConfigState} lang={prefs.lang} />;
      case 'transfer_amount':
        return <TransferAmountView data={stateData as TransferAmountState} lang={prefs.lang} />;
      case 'power_charge':
        return <PowerChargeView data={stateData as PowerChargeState} lang={prefs.lang} />;
      case 'ringer':
        return <RingerView data={stateData as RingerState} lang={prefs.lang} />;
      default:
        return <div className="swk-empty">Unknown SWK view: {view}</div>;
    }
  };

  return (
    <SpriteContext.Provider value={sprites}>
      <div className="swk-app">
        <main key={view} className="swk-app__content">
          {renderView()}
        </main>
      </div>
    </SpriteContext.Provider>
  );
}
