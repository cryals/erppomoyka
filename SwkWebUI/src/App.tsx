import { createContext, useContext, useEffect, useState } from 'react';
import { Placeholder, Spinner } from '@swk/components';
import {
  applyPreferencesToDom,
  DEFAULT_PREFS,
  getInitialViewFromQuery,
  registerBridgeReceiver,
  sendAction,
  type SwkPreferences,
} from './bridge';
import { tr } from './i18n';
import { SiliconAppearanceView, type SiliconAppearanceState } from './views/SiliconAppearanceView';
import { SiliconLawsView, type SiliconLawsState } from './views/SiliconLawsView';
import { AiFixerView, type AiFixerState } from './views/AiFixerView';
import { BorgView, type BorgState } from './views/BorgView';
import { HolopadView, type HolopadState } from './views/HolopadView';
import { CommunicationsView, type CommunicationsState } from './views/CommunicationsView';
import { AgentCardView, type AgentCardState } from './views/AgentCardView';
import { IdCardConsoleView, type IdCardConsoleState } from './views/IdCardConsoleView';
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
import { GasTankView, type GasTankState } from './views/GasTankView';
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
import { FieldView, type FieldState } from './views/FieldView';
import { FactoryFilterView, type FactoryFilterState } from './views/FactoryFilterView';
import { NavMapBeaconView, type NavMapBeaconState } from './views/NavMapBeaconView';
import { CargoView, type CargoState } from './views/CargoView';
import { FundingView, type FundingState } from './views/FundingView';
import { BountyView, type BountyState } from './views/BountyView';
import { SwordView, type SwordState } from './views/SwordView';
import { GpsView, type GpsState } from './views/GpsView';
import { RetrievalView, type RetrievalState } from './views/RetrievalView';
import { SprayView, type SprayState } from './views/SprayView';
import { CrayonView, type CrayonState } from './views/CrayonView';
import { WarView, type WarState } from './views/WarView';
import { DeviceView, type DeviceState } from './views/DeviceView';
import { FlatpackView, type FlatpackState } from './views/FlatpackView';
import {
  AnomalyScannerView, ForensicScannerView, NodeScannerView, GeneticsScannerView, PlantAnalyzerView,
  type GeneticsScannerState, type PlantAnalyzerState,
  type AnomalyScannerState, type ForensicScannerState, type NodeScannerState,
} from './views/ScannerView';
import { ForensicHistoryView, ForensicSlotsView, type ForensicHistoryState, type ForensicSlotsState } from './views/ForensicView';
import { ResearchConsoleView, type ResearchConsoleState } from './views/ResearchConsoleView';
import { DiskConsoleView, ResearchMachineView, type DiskConsoleState, type ResearchMachineState } from './views/ResearchMachineView';
import { OreSiloView, type OreSiloState } from './views/OreSiloView';
import { IntercomView, type IntercomState } from './views/IntercomView';
import { SettingsView, type SettingsState } from './views/SettingsView';
import { AnomalyGeneratorView, type AnomalyGeneratorState } from './views/AnomalyGeneratorView';
import { TapeRecorderView, type TapeRecorderState } from './views/TapeRecorderView';
import { JukeboxView, type JukeboxState } from './views/JukeboxView';
import { ClipboardView, type ClipboardState } from './views/ClipboardView';
import { PaperView, type PaperState } from './views/PaperView';
import { NewsWriterView, type NewsWriterState } from './views/NewsWriterView';
import { FaxView, type FaxState } from './views/FaxView';
import { AdminFaxView, type AdminFaxState } from './views/AdminFaxView';
import { WhiteboardView, type WhiteboardState } from './views/WhiteboardView';
import { PaintView, type PaintState } from './views/PaintView';
import { RadialView, type RadialState } from './views/RadialView';
import { ChoiceView, type ChoiceState } from './views/ChoiceView';
import { ChameleonView, type ChameleonState } from './views/ChameleonView';
import { CameraSetupView, type CameraSetupState } from './views/CameraSetupView';
import { HeadsetChannelsView, type HeadsetChannelsState } from './views/HeadsetChannelsView';
import { SignalTimerView, type SignalTimerState } from './views/SignalTimerView';
import { VoiceMaskView, type VoiceMaskState } from './views/VoiceMaskView';
import { RecruitmentView, type RecruitmentState } from './views/RecruitmentView';
import { RecruitmentMemberListView, type RecruitmentMemberListState } from './views/RecruitmentMemberListView';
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
    // A catalogue may deliver dozens of individual sprite messages per paint.
    let pending: SpriteVersionMap = { entities: {}, protos: {} };
    let frame: number | undefined;
    function queueSprite(group: keyof SpriteVersionMap, key: string, version: number) {
      pending[group][key] = version;
      if (frame !== undefined) return;
      frame = requestAnimationFrame(() => {
        frame = undefined;
        const batch = pending;
        pending = { entities: {}, protos: {} };
        setSprites((prev) => ({
          entities: { ...prev.entities, ...batch.entities },
          protos: { ...prev.protos, ...batch.protos },
        }));
      });
    }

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
        queueSprite('entities', envelope.key, envelope.v ?? Date.now());
      } else if (envelope.type === 'proto_sprite' && envelope.id) {
        queueSprite('protos', envelope.id, envelope.v ?? Date.now());
      }
    });

    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key !== 'Escape') return;
      if (document.querySelector('[role="dialog"][aria-modal="true"], [aria-haspopup="listbox"][aria-expanded="true"]')) return;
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
      if (frame !== undefined) cancelAnimationFrame(frame);
      unregister();
    };
  }, []);

  const renderView = () => {
    if (!stateData) {
      return <Spinner label={tr(prefs.lang, 'loading')} />;
    }

    switch (view) {
      case 'silicon_appearance':
        return <SiliconAppearanceView data={stateData as SiliconAppearanceState} lang={prefs.lang} />;
      case 'silicon_laws':
        return <SiliconLawsView data={stateData as SiliconLawsState} />;
      case 'ai_fixer': {
        const fixer = stateData as AiFixerState;
        return <AiFixerView key={String(fixer.revision) + fixer.locked + fixer.busy} data={fixer} />;
      }
      case 'borg':
        return <BorgView data={stateData as BorgState} />;
      case 'holopad':
        return <HolopadView data={stateData as HolopadState} lang={prefs.lang} />;
      case 'communications':
        return <CommunicationsView data={stateData as CommunicationsState} lang={prefs.lang} />;
      case 'agent_card':
        return <AgentCardView data={stateData as AgentCardState} />;
      case 'id_console':
        return <IdCardConsoleView data={stateData as IdCardConsoleState} />;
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
      case 'gas_tank':
        return <GasTankView data={stateData as GasTankState} lang={prefs.lang} />;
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
      case 'field':
        return <FieldView key={(stateData as FieldState).kind} data={stateData as FieldState} />;
      case 'factory_filter':
        return <FactoryFilterView key={(stateData as FactoryFilterState).kind} data={stateData as FactoryFilterState} />;
      case 'nav_beacon':
        return <NavMapBeaconView data={stateData as NavMapBeaconState} />;
      case 'cargo':
        return <CargoView data={stateData as CargoState} lang={prefs.lang} />;
      case 'funding':
        return <FundingView key={(stateData as FundingState).revision} data={stateData as FundingState} />;
      case 'bounty':
        return <BountyView data={stateData as BountyState} />;
      case 'sword':
        return <SwordView data={stateData as SwordState} />;
      case 'gps':
        return <GpsView data={stateData as GpsState} />;
      case 'retrieval':
        return <RetrievalView data={stateData as RetrievalState} lang={prefs.lang} />;
      case 'spray':
        return <SprayView data={stateData as SprayState} lang={prefs.lang} />;
      case 'crayon':
        return <CrayonView data={stateData as CrayonState} />;
      case 'war':
        return <WarView data={stateData as WarState} />;
      case 'device':
        return <DeviceView data={stateData as DeviceState} />;
      case 'flatpack':
        return <FlatpackView data={stateData as FlatpackState} lang={prefs.lang} />;
      case 'genetics_scanner':
        return <GeneticsScannerView data={stateData as GeneticsScannerState} />;
      case 'plant_analyzer':
        return <PlantAnalyzerView data={stateData as PlantAnalyzerState} lang={prefs.lang} />;
      case 'anomaly_scanner':
        return <AnomalyScannerView data={stateData as AnomalyScannerState} />;
      case 'node_scanner':
        return <NodeScannerView data={stateData as NodeScannerState} />;
      case 'forensic_scanner':
        return <ForensicScannerView data={stateData as ForensicScannerState} />;
      case 'forensic_history':
        return <ForensicHistoryView data={stateData as ForensicHistoryState} />;
      case 'forensic_slots':
        return <ForensicSlotsView data={stateData as ForensicSlotsState} />;
      case 'research_console':
        return <ResearchConsoleView data={stateData as ResearchConsoleState} lang={prefs.lang} />;
      case 'research_disk':
        return <DiskConsoleView data={stateData as DiskConsoleState} />;
      case 'research_machine':
        return <ResearchMachineView data={stateData as ResearchMachineState} />;
      case 'ore_silo':
        return <OreSiloView data={stateData as OreSiloState} lang={prefs.lang} />;
      case 'intercom':
        return <IntercomView data={stateData as IntercomState} />;
      case 'settings':
        return <SettingsView key={(stateData as SettingsState).revision} data={stateData as SettingsState} />;
      case 'anomaly_generator':
        return <AnomalyGeneratorView data={stateData as AnomalyGeneratorState} />;
      case 'tape_recorder':
        return <TapeRecorderView data={stateData as TapeRecorderState} />;
      case 'jukebox':
        return <JukeboxView data={stateData as JukeboxState} />;
      case 'clipboard':
        return <ClipboardView data={stateData as ClipboardState} />;
      case 'paper':
        return <PaperView data={stateData as PaperState} />;
      case 'news_writer':
        return <NewsWriterView data={stateData as NewsWriterState} />;
      case 'fax':
        return <FaxView data={stateData as FaxState} />;
      case 'admin_fax':
        return <AdminFaxView data={stateData as AdminFaxState} />;
      case 'whiteboard':
        return <WhiteboardView data={stateData as WhiteboardState} />;
      case 'paint':
        return <PaintView data={stateData as PaintState} />;
      case 'radial':
        return <RadialView key={(stateData as RadialState).revision} data={stateData as RadialState} lang={prefs.lang} />;
      case 'choice':
        return <ChoiceView data={stateData as ChoiceState} lang={prefs.lang} />;
      case 'chameleon':
        return <ChameleonView data={stateData as ChameleonState} />;
      case 'camera_setup':
        return <CameraSetupView data={stateData as CameraSetupState} lang={prefs.lang} />;
      case 'headset_channels':
        return <HeadsetChannelsView data={stateData as HeadsetChannelsState} lang={prefs.lang} />;
      case 'signal_timer':
        return <SignalTimerView data={stateData as SignalTimerState} />;
      case 'voice_mask':
        return <VoiceMaskView data={stateData as VoiceMaskState} />;
      case 'recruitment':
        return <RecruitmentView data={stateData as RecruitmentState} />;
      case 'recruitment_members':
        return <RecruitmentMemberListView data={stateData as RecruitmentMemberListState} />;
      case 'ringer':
        return <RingerView data={stateData as RingerState} lang={prefs.lang} />;
      default:
        return <Placeholder title={"Unknown SWK view: " + view} />;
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
