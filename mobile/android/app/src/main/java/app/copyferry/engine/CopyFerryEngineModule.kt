package app.copyferry.engine

import app.copyferry.engine.pairing.PairingException
import app.copyferry.engine.spec.NativeCopyFerryEngineSpec
import com.facebook.react.BaseReactPackage
import com.facebook.react.bridge.Arguments
import com.facebook.react.bridge.NativeModule
import com.facebook.react.bridge.Promise
import com.facebook.react.bridge.ReactApplicationContext
import com.facebook.react.bridge.WritableMap
import com.facebook.react.module.model.ReactModuleInfo
import com.facebook.react.module.model.ReactModuleInfoProvider
import com.google.mlkit.vision.barcode.common.Barcode
import com.google.mlkit.vision.codescanner.GmsBarcodeScannerOptions
import com.google.mlkit.vision.codescanner.GmsBarcodeScanning
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.launch

/** Thin bridge: forwards commands to [Engine] and pushes its state to JS. */
class CopyFerryEngineModule(context: ReactApplicationContext) : NativeCopyFerryEngineSpec(context) {
  private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main)

  override fun getName() = NAME

  override fun initialize() {
    super.initialize()
    scope.launch { Engine.state.collect { emitOnStateChanged(it.toMap()) } }
  }

  override fun invalidate() {
    scope.cancel()
    super.invalidate()
  }

  override fun getState(): WritableMap = Engine.state.value.toMap()

  override fun scanAndPair(promise: Promise) {
    val activity = reactApplicationContext.currentActivity ?: return promise.reject("NO_ACTIVITY", "App is not in front")
    val options = GmsBarcodeScannerOptions.Builder().setBarcodeFormats(Barcode.FORMAT_QR_CODE).build()
    GmsBarcodeScanning.getClient(activity, options).startScan()
      .addOnSuccessListener { code ->
        scope.launch {
          try { promise.resolve(Engine.pairFromQr(code.rawValue.orEmpty())) }
          catch (e: PairingException) { promise.reject(e.code, e.code) }
        }
      }
      .addOnCanceledListener { promise.reject("CANCELLED", "Scan cancelled") }
      // Usually no Google Play services: the user can type the PC address instead.
      .addOnFailureListener { promise.reject("SCANNER_UNAVAILABLE", it.message) }
  }

  override fun startManualPair(address: String, promise: Promise) {
    scope.launch {
      try { promise.resolve(Engine.startManualPair(address)) }
      catch (e: PairingException) { promise.reject(e.code, e.code) }
    }
  }

  override fun confirmManualPair(accept: Boolean, promise: Promise) {
    scope.launch {
      try { promise.resolve(Engine.confirmManualPair(accept)) }
      catch (e: PairingException) { promise.reject(e.code, e.code) }
    }
  }

  override fun unpair(pcId: String, promise: Promise) {
    scope.launch { Engine.unpair(pcId); promise.resolve(null) }
  }

  override fun reconnect() {
    Engine.refresh()
    Engine.reconnectNow()
  }

  private fun Engine.State.toMap(): WritableMap = Arguments.createMap().apply {
    putString("status", status)
    putString("error", error.orEmpty())
    putArray("pcs", Arguments.createArray().apply {
      pcs.forEach { pc ->
        pushMap(Arguments.createMap().apply {
          putString("id", pc.id)
          putString("name", pc.name)
          putString("status", pc.status)
          putDouble("lastSeenAt", pc.lastSeenAt?.toDouble() ?: -1.0)
        })
      }
    })
  }

  companion object {
    const val NAME = "CopyFerryEngine"
  }
}

class CopyFerryEnginePackage : BaseReactPackage() {
  override fun getModule(name: String, reactContext: ReactApplicationContext): NativeModule? =
    if (name == CopyFerryEngineModule.NAME) CopyFerryEngineModule(reactContext) else null

  override fun getReactModuleInfoProvider() = ReactModuleInfoProvider {
    mapOf(CopyFerryEngineModule.NAME to ReactModuleInfo(
      CopyFerryEngineModule.NAME, CopyFerryEngineModule::class.java.name,
      false, false, false, true))
  }
}
