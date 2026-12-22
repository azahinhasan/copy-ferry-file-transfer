package app.copyferry

import android.app.Application
import app.copyferry.engine.CopyFerryEnginePackage
import app.copyferry.engine.Engine
import com.facebook.react.PackageList
import com.facebook.react.ReactApplication
import com.facebook.react.ReactHost
import com.facebook.react.ReactNativeApplicationEntryPoint.loadReactNative
import com.facebook.react.defaults.DefaultReactHost.getDefaultReactHost

class MainApplication : Application(), ReactApplication {

  override val reactHost: ReactHost by lazy {
    getDefaultReactHost(
      context = applicationContext,
      packageList = PackageList(this).packages.apply { add(CopyFerryEnginePackage()) },
    )
  }

  override fun onCreate() {
    super.onCreate()
    Engine.init(this) // the engine runs with or without the React Native UI
    loadReactNative(this)
  }
}
