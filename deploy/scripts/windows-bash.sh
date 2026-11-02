# Windows bootstrap: найти Git Bash/MSYS2 и включить его
# как SHELL для рецептов, плюс дотянуть его утилиты в PATH.
ifeq ($(OS),Windows_NT)
  BASH := $(wildcard C:/PROGRA~1/Git/bin/bash.exe)
  ifeq ($(BASH),)
    BASH := $(wildcard C:/PROGRA~2/Git/bin/bash.exe)
  endif
  ifeq ($(BASH),)
    BASH := $(wildcard $(LOCALAPPDATA)/Programs/Git/bin/bash.exe)
  endif
  ifeq ($(BASH),)
    BASH := $(wildcard C:/msys64/usr/bin/bash.exe)
  endif
  ifeq ($(BASH),)
    BASH := $(wildcard C:/tools/msys64/usr/bin/bash.exe)
  endif
  ifeq ($(BASH),)
    BASH := $(wildcard C:/Program?Files/Git/bin/bash.exe)
    ifneq ($(BASH),)
      $(warning bash found only under a path with spaces: make may fail, reinstall Git for Windows)
    endif
  endif
  ifneq ($(BASH),)
    BASH_ROOT := $(subst bin/bash.exe,,$(BASH))
    SHELL := $(BASH)
    .SHELLFLAGS := -c
    ifeq ($(MSYSTEM),)
      export PATH := $(BASH_ROOT)bin;$(BASH_ROOT)usr/bin;$(PATH)
    endif
  else
    $(warning bash not found, install Git for Windows: make will use the default shell)
  endif
endif